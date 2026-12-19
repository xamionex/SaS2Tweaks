using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Timers;
using BepInEx;
using BepInEx.NET.Common;
using HarmonyLib;

namespace SaS2Tweaks;

[BepInPlugin(PluginInfo.PluginGuid, PluginInfo.PluginName, PluginInfo.PluginVersion)]
[BepInDependency("amione.SaS2ModOptions", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("amione.SaS2DevTools", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("amione.SaS2SplitScreen", BepInDependency.DependencyFlags.SoftDependency)]
// ReSharper disable once ClassNeverInstantiated.Global
public class SaS2Tweaks : BasePlugin
{
    internal static SaS2Tweaks Instance;
    private Harmony _harmony;
    private FileSystemWatcher _configWatcher;
    private Timer _debounceTimer;

    public override void Load()
    {
        Instance = this;

        GlobalSettings.Bind(Config);

        var modOptionsType = Type.GetType("SaS2ModOptions.SaS2ModOptions, amione.SaS2ModOptions");
        if (modOptionsType != null)
        {
            TryRegisterModOptions();
            Log.LogInfo("Registered configs with SaS2ModOptions.");
        }
        else
        {
            Log.LogInfo("SaS2ModOptions not present, config file only.");
        }

        var dir = Path.GetDirectoryName(Config.ConfigFilePath);
        var file = Path.GetFileName(Config.ConfigFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            _configWatcher = new FileSystemWatcher(dir, file)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = true
            };
            _debounceTimer = new Timer(1000) { AutoReset = false };
            _debounceTimer.Elapsed += (_, _) =>
            {
                Config.Reload();
                Log.LogInfo("Configuration reloaded.");
            };
            _configWatcher.Changed += (_, _) =>
            {
                _debounceTimer.Stop();
                _debounceTimer.Start();
            };
        }

        _harmony = new Harmony(PluginInfo.PluginGuid);
        _harmony.PatchAll();
        Log.LogInfo($"{PluginInfo.PluginName} v{PluginInfo.PluginVersion} loaded.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TryRegisterModOptions()
    {
        var order = 0;
        const string mod = "Tweaks";
        string cat;

        // Stat Regen
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.HealthRegenRate,
            mod, cat = "Regen", "HP Regen Rate", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.StaminaRegenRate,
            mod, cat, "Stamina Regen Rate", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.ManaRegenRate,
            mod, cat, "Mana Regen Rate", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.RageRegenRate,
            mod, cat, "Rage Regen Rate", order += 1);

        // Consumable Regen
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.HealthPotionRegenEnabled,
            mod, cat, "Health Potion Auto-Regen", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.HealthPotionRegenDelay,
            mod, cat, "  Health Potion Delay", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.FocusPotionRegenEnabled,
            mod, cat, "Focus Potion Auto-Regen", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.FocusPotionRegenDelay,
            mod, cat, "  Focus Potion Delay", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.RangedAmmoRegenEnabled,
            mod, cat, "Ammo Auto-Regen", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.RangedAmmoRegenDelay,
            mod, cat, "  Ammo Regen Delay", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.GrayPearlRegenEnabled,
            mod, cat, "Gray Pearl Auto-Regen", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.GrayPearlRegenDelay,
            mod, cat, "  Gray Pearl Delay", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.GrayPearlRegenLimit,
            mod, cat, "  Gray Pearl Limit", order += 1);

        // General / Damage / Combat
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.DoNotDropSaltOnDeath,
            mod, cat = "Combat", "No Salt Drop on Death", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.MouseCursorInversionDisabled,
            mod, cat, "Disable Cursor Inversion", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.PlayerDamageMultiplier,
            mod, cat, "Player Damage Multiplier", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.PlayerDefenseMultiplier,
            mod, cat, "Player Defense Multiplier", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.ParryWindowFrames,
            mod, cat, "Parry Window (frames)", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.ParryCooldown,
            mod, cat, "Parry Cooldown (sec)", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.BlockStaminaMultiplier,
            mod, cat, "Block Stamina Multiplier", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.DropRateMultiplier,
            mod, cat, "Drop Rate Multiplier", order += 1);

        // Debug
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.DebugInfoEnabled,
            mod, "Debug", "Debug Overlay", order += 1);

        // Co-op
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.P2CanTriggerDoors,
            mod, cat = "Coop", "P2 Can Trigger Doors", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.SuppressMenuTeleport,
            mod, cat, "Suppress Menu Teleport", order += 1);

        // Camera
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.Player1AimsCamera,
            mod, cat, "P1 Aims Camera", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.Player2AimsCamera,
            mod, cat, "P2 Aims Camera", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.CameraPriority,
            mod, cat, "Camera Priority", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.Player1MovesCameraWhenAiming,
            mod, cat, "P1 Moves Camera When Aiming", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.Player2MovesCameraWhenAiming,
            mod, cat, "P2 Moves Camera When Aiming", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.P2FinisherEffects,
            mod, cat, "P2 Finisher Effects", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.P2HitEffects,
            mod, cat, "P2 Hit Effects", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.P2DaggerFocus,
            mod, cat, "P2 Dagger Focus", order += 1);

        // Inventory
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.SkipInvalidInventoryItems,
            mod, cat = "Inventory", "Skip Invalid Inventory Items", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.KeepItemsByName,
            mod, cat, "Keep Items By Name", order += 1);

        // Saves
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.EnableExtraSaveSlots,
            mod, cat = "Saves", "Enable Extra Save Slots", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.SaveSlots,
            mod, cat, "Save Slots", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(GlobalSettings.SaveOnLeave,
            mod, cat, "Save Characters On Leave", order += 1, acceptableValues: GlobalSettings.LeaveModes);

        // Keybinds (rebindable keyboard + gamepad combos).
        SaS2ModOptions.SaS2ModOptions.RegisterKeybind(GlobalSettings.TeleportBind.Config,
            mod, cat = "Keybinds", "Teleport To Partner", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterKeybind(GlobalSettings.P1AimsCameraBind.Config,
            mod, cat, "P1 Aims Camera", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterKeybind(GlobalSettings.TogglePriorityBind.Config,
            mod, cat, "Toggle Camera Priority", order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterKeybind(GlobalSettings.CyclePriorityBind.Config,
            mod, cat, "Cycle Camera Priority", order += 1);
    }

    public override bool Unload()
    {
        _configWatcher?.Dispose();
        _debounceTimer?.Dispose();
        _harmony?.UnpatchSelf();
        return base.Unload();
    }
}
