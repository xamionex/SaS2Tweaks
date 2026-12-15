using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using HarmonyLib;
using ProjectMage;
using ProjectMage.player;
using ProjectMage.player.save;

namespace SaS2Tweaks;

/// Expands the save list beyond the vanilla 6 slots.
/// The array size comes from GlobalSettings.SaveSlotCount and extra slots are loaded after the
/// vanilla StorageJob read loop finishes reading slots 0-5.
[HarmonyPatch]
internal static class MoreSaveSlots
{
    private const int VanillaSlotCount = 6;

    private static bool _preloadPending;
    private static bool _preloading;
    private static string _pendingSaveDir;
    private static int _pendingPlayerIdx = -1;

    private static readonly MethodInfo ReadSaveMethod = typeof(PlayerSave).GetMethod("Read",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly MethodInfo CopySaveMethod = typeof(PlayerSave).GetMethod("CopyFromPlayerSave",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    [HarmonyPatch(typeof(PlayerSaveList), MethodType.Constructor, new[] { typeof(Player) })]
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> PlayerSaveListCtor_Transpiler(
        IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        var getCount = AccessTools.Method(typeof(GlobalSettings), nameof(GlobalSettings.GetSaveSlotCount));

        for (var i = 0; i < codes.Count - 1; i++)
        {
            if (codes[i].opcode != OpCodes.Ldc_I4_6 ||
                codes[i + 1].opcode != OpCodes.Newarr ||
                !(codes[i + 1].operand is Type type) ||
                type != typeof(PlayerSave)) continue;

            codes[i].opcode = OpCodes.Call;
            codes[i].operand = getCount;
            return codes;
        }

        SaS2Tweaks.Instance?.Log?.LogWarning(
            "[MoreSaveSlots] PlayerSaveList constructor pattern not found, extra slots inactive.");
        return codes;
    }

    [HarmonyPatch(typeof(IPlatformImpl), nameof(IPlatformImpl.GetSaveFiles))]
    [HarmonyPrefix]
    private static bool GetSaveFiles_Prefix(string path, int playerIdx, ref List<string> __result)
    {
        var player = PlayerMgr.player[playerIdx];
        if (player?.playerSaveList?.playerSave == null)
            return true;

        var saveList = player.playerSaveList;
        saveList.readComplete = false;

        _pendingSaveDir = path;
        _pendingPlayerIdx = playerIdx;
        _preloadPending = saveList.playerSave.Length > VanillaSlotCount;

        // Return one entry per save slot, in slot order. Missing slots keep their position so
        // vanilla's first six slots map to the correct files. Slots above 6 are loaded separately.
        var list = new List<string>();
        var saves = saveList.playerSave;
        for (var i = 0; i < saves.Length; i++)
        {
            var primary = Path.Combine(path, saves[i].saveName);
            var backup = primary + "b";
            if (File.Exists(primary))
                list.Add(primary);
            else if (File.Exists(backup))
                list.Add(backup);
            else
                list.Add(primary);
        }

        __result = list;
        return false;
    }

    [HarmonyPatch(typeof(PlayerSave), "Read")]
    [HarmonyPrefix]
    private static bool PlayerSaveRead_Prefix(string fileName)
    {
        if (_preloadPending && !_preloading)
        {
            _preloadPending = false;
            PreloadExtraSlots();
        }

        if (string.IsNullOrEmpty(fileName)) return false;
        if (!fileName.EndsWith("slvb", StringComparison.Ordinal))
            return File.Exists(fileName);

        var primary = fileName.Substring(0, fileName.Length - 1);
        if (!File.Exists(fileName))
        {
            if (File.Exists(primary))
                throw new InvalidDataException("Backup save '" + Path.GetFileName(fileName) + "' is missing.");
            return false;
        }
        if (!File.Exists(primary)) return true;

        var primaryName = TryReadCharacterName(primary);
        var backupName = TryReadCharacterName(fileName);
        if (primaryName != null && backupName != null &&
            !string.Equals(primaryName, backupName, StringComparison.Ordinal))
        {
            var message = "Skipping backup save '" + Path.GetFileName(fileName) + "' because it belongs to '" +
                          backupName + "' while '" + Path.GetFileName(primary) + "' belongs to '" + primaryName + "'.";
            SaS2Tweaks.Instance?.Log?.LogWarning("[MoreSaveSlots] " + message);
            throw new InvalidDataException(message);
        }

        if (primaryName != null && backupName != null)
            SaS2Tweaks.Instance?.Log?.LogWarning("[MoreSaveSlots] Loading same-character backup '" +
                Path.GetFileName(fileName) + "' for '" + primaryName + "'.");
        return true;
    }

    [HarmonyPatch(typeof(PlayerSave), "Read")]
    [HarmonyFinalizer]
    private static Exception PlayerSaveRead_Finalizer(Exception __exception, string fileName)
    {
        if (__exception != null)
            SaS2Tweaks.Instance?.Log?.LogWarning("[MoreSaveSlots] Failed to read save '" + fileName + "': " +
                __exception.Message);
        return __exception;
    }

    /// Loads slots above the vanilla six directly into the save list. Runs on the StorageJob worker
    /// thread right after the vanilla job resets the list and before it marks the read complete.
    private static void PreloadExtraSlots()
    {
        if (string.IsNullOrEmpty(_pendingSaveDir) || _pendingPlayerIdx < 0 ||
            _pendingPlayerIdx >= PlayerMgr.player.Length) return;

        var player = PlayerMgr.player[_pendingPlayerIdx];
        var saveList = player?.playerSaveList;
        var saves = saveList?.playerSave;
        if (saves == null || saves.Length <= VanillaSlotCount) return;

        _preloading = true;
        try
        {
            for (var i = VanillaSlotCount; i < saves.Length; i++)
            {
                var target = saves[i];
                if (target == null) continue;

                var primary = Path.Combine(_pendingSaveDir, target.saveName);
                var backup = primary + "b";
                var temp = new PlayerSave(i, player);
                var loaded = false;

                if (File.Exists(primary))
                    loaded = TryReadSlot(temp, primary, i);

                if (!loaded && File.Exists(backup))
                    loaded = TryReadSlot(temp, backup, i);

                if (!loaded) continue;

                if (Monitor.TryEnter(saveList.playerSaveSemaphore, 1000))
                {
                    try
                    {
                        CopySaveMethod?.Invoke(target, new object[] { temp });
                    }
                    finally
                    {
                        Monitor.Exit(saveList.playerSaveSemaphore);
                    }
                }
            }
        }
        finally
        {
            _preloading = false;
            _pendingSaveDir = null;
            _pendingPlayerIdx = -1;
        }
    }

    private static bool TryReadSlot(PlayerSave save, string fileName, int slot)
    {
        try
        {
            ReadSaveMethod?.Invoke(save, new object[] { fileName });
            return save.exists;
        }
        catch (Exception ex)
        {
            var inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
            SaS2Tweaks.Instance?.Log?.LogWarning("[MoreSaveSlots] Failed to read slot " + (slot + 1) +
                " from '" + Path.GetFileName(fileName) + "': " + inner.Message);
            return false;
        }
    }

    private static string TryReadCharacterName(string fileName)
    {
        try
        {
            var bytes = File.ReadAllBytes(fileName);
            if (bytes.Length < 8) return null;
            var version = BitConverter.ToInt32(bytes, 0);
            if (version < 17 || version > 19) return null;

            var data = bytes;
            if (version >= 18)
            {
                data = (byte[])bytes.Clone();
                for (var i = 0; i < data.Length - 16; i++)
                    data[i] ^= (byte)version;
            }

            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                reader.ReadInt32();
                return reader.ReadString();
            }
        }
        catch
        {
            return null;
        }
    }
}
