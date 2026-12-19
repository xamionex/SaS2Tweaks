using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LootHero.loot;
using ProjectMage.player;
using ProjectMage.player.menu.levels;
using ProjectMage.player.save;

namespace SaS2Tweaks;

/// The payload only exists inside the save file. It is added while a save is written and removed as soon as one is read, so the running game never sees it.
/// Missing items are held beside their equipment object and follow it through every copy.
[HarmonyPatch]
internal static class InventoryNamesPatch
{
    private static readonly ConditionalWeakTable<PlayerEquipment, List<InventoryNames.Item>> Missing = new();

    private static readonly Action<PlayerItem> SetArtifactData =
        AccessTools.MethodDelegate<Action<PlayerItem>>(AccessTools.Method(typeof(PlayerItem), "SetArtifactData"));

    private static bool Enabled => GlobalSettings.KeepItemsByName?.Value == true;

    private static List<InventoryNames.Item> MissingFor(PlayerEquipment equipment) =>
        Missing.TryGetValue(equipment, out var items) ? items : null;

    private static void SetMissing(PlayerEquipment equipment, List<InventoryNames.Item> items)
    {
        Missing.Remove(equipment);
        if (items is { Count: > 0 })
            Missing.Add(equipment, items);
    }

    [HarmonyPatch(typeof(PlayerSave), "Write")]
    [HarmonyPrefix]
    private static void Write_Prefix(PlayerSave __instance, out bool __state)
    {
        __state = false;
        try
        {
            var missing = MissingFor(__instance.equipment);
            // Items already set aside are written even with the setting off, otherwise turning it off would delete them.
            if (!Enabled && missing == null)
                return;

            var present = __instance.equipment.invItem.Select(item => new InventoryNames.Item
            {
                Index = item.lootIdx,
                Upgrade = item.upgrade,
                Name = item.lootIdx >= 0 && item.lootIdx < LootCatalog.lootDef.Count
                    ? LootCatalog.lootDef[item.lootIdx].name
                    : ""
            });

            var payload = InventoryNames.Encode(present, missing ?? new List<InventoryNames.Item>());
            __instance.flags.flags.RemoveAll(InventoryNames.IsChunk);
            __instance.flags.flags.AddRange(InventoryNames.Split(payload));
            __state = true;
        }
        catch (Exception ex)
        {
            SaS2Tweaks.Instance?.Log.LogError("[Tweaks] Could not store item names, the save is written without them: " + ex);
        }
    }

    [HarmonyPatch(typeof(PlayerSave), "Write")]
    [HarmonyFinalizer]
    private static void Write_Finalizer(PlayerSave __instance, bool __state)
    {
        if (__state)
            __instance.flags.flags.RemoveAll(InventoryNames.IsChunk);
    }

    // Loading a save calls this before the positions are corrected, and it throws on a position past the end of the catalog.
    [HarmonyPatch(typeof(PlayerEquipment), "UpdateAbilityItems")]
    [HarmonyPrefix]
    private static bool UpdateAbilityItems_Prefix(PlayerEquipment __instance) =>
        __instance.invItem.All(item => item.lootIdx >= 0 && item.lootIdx < LootCatalog.lootDef.Count);

    [HarmonyPatch(typeof(PlayerSave), "Read")]
    [HarmonyPostfix]
    private static void Read_Postfix(PlayerSave __instance)
    {
        // With the setting off the payload stays in the flags, so nothing is lost if it is turned on again.
        if (!Enabled || LootCatalog.lootDef == null || LootCatalog.lootDef.Count == 0)
            return;

        var flags = __instance.flags?.flags;
        var payload = flags == null ? null : InventoryNames.Join(flags);
        if (payload == null)
            return;

        try
        {
            var equipment = __instance.equipment;
            var originals = equipment.invItem.ToList();
            var loaded = originals.Select(item => new InventoryNames.Item
            {
                Index = item.lootIdx, Count = item.count, Upgrade = item.upgrade, Stockpiled = item.stockPiled
            }).ToList();
            var sources = loaded.Select((item, i) => new { item, i }).ToDictionary(x => x.item, x => originals[x.i]);

            var result = InventoryNames.Restore(loaded, equipment.equippedItem, payload, LootCatalog.GetLootIdxOrNegative);

            var rebuilt = result.Items.Select(entry =>
            {
                var returned = !sources.TryGetValue(entry, out var item);
                if (returned)
                    item = new PlayerItem(entry.Index, entry.Count, entry.Upgrade) { stockPiled = entry.Stockpiled };
                else if (item.lootIdx != entry.Index || item.upgrade != entry.Upgrade)
                {
                    // Artifact data was built from the old position, and building it can change the upgrade value.
                    item.lootIdx = entry.Index;
                    item.upgrade = entry.Upgrade;
                    item.artifactData = null;
                    SetArtifactData(item);
                }

                return item;
            }).ToList();

            equipment.invItem.Clear();
            equipment.invItem.AddRange(rebuilt);
            Array.Copy(result.Equipped, equipment.equippedItem, result.Equipped.Length);
            SetMissing(equipment, result.Missing);
            __instance.flags.flags.RemoveAll(InventoryNames.IsChunk);
            equipment.UpdateAbilityItems(false);

            if (result.Stale)
                SaS2Tweaks.Instance?.Log.LogWarning("[Tweaks] " + __instance.name + " was saved without item names since the last stored list, so item positions were left as they are.");
            foreach (var item in result.Missing)
                SaS2Tweaks.Instance?.Log.LogInfo("[Tweaks] " + __instance.name + " owns " + item.Name + ", which is not in the catalog. It is kept in the save and not loaded.");
        }
        catch (Exception ex)
        {
            SaS2Tweaks.Instance?.Log.LogError("[Tweaks] Could not restore items by name, the inventory is left as saved: " + ex);
        }
    }

    [HarmonyPatch(typeof(PlayerEquipment), "CopyFrom")]
    [HarmonyPostfix]
    private static void CopyFrom_Postfix(PlayerEquipment __instance, PlayerEquipment equipment)
    {
        SetMissing(__instance, MissingFor(equipment)?.ToList());
    }

    // A reset or a newly created character must not inherit the previous character's missing items.
    [HarmonyPatch(typeof(PlayerEquipment), "Reset")]
    [HarmonyPostfix]
    private static void Reset_Postfix(PlayerEquipment __instance) => Missing.Remove(__instance);

    [HarmonyPatch(typeof(PlayerEquipment), "Read")]
    [HarmonyPrefix]
    private static void EquipmentRead_Prefix(PlayerEquipment __instance) => Missing.Remove(__instance);

    [HarmonyPatch(typeof(LevelCharacterCreator), "UpdatePlayerEquipment")]
    [HarmonyPrefix]
    private static void NewCharacter_Prefix(LevelCharacterCreator __instance) => Missing.Remove(__instance.player.equipment);
}
