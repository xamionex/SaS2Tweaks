using System;
using BepInEx.Configuration;

namespace SaS2Tweaks;

/// Which player the camera focuses on in local co-op.
public enum CameraPriorityMode
{
    /// Camera centers between both players (vanilla behavior).
    Midpoint,

    /// Camera follows Player 1.
    Player1,

    /// Camera follows Player 2.
    Player2
}

public static class GlobalSettings
{
    /// When true, aiming with a ranged weapon moves the camera toward the aim direction (vanilla).
    /// When false, the camera stays fixed on the player.
    public static ConfigEntry<bool> Player1MovesCameraWhenAiming;

    /// Same for Player 2 in local co-op.
    public static ConfigEntry<bool> Player2MovesCameraWhenAiming;

    /// When true, Player 2 can walk through layer-change doors independently.
    /// Doing so teleports Player 1 to Player 2's new position instead of resetting Player 2 back to Player 1.
    public static ConfigEntry<bool> P2CanTriggerDoors;

    /// When true, opening a menu (inventory, map, etc.) will not teleport the menu-opener to their coop partner.
    public static ConfigEntry<bool> SuppressMenuTeleport;

    /// When true, Player 1's right-stick aim offsets the camera (vanilla).
    /// Set false to stop P1's aim from panning the view.
    public static ConfigEntry<bool> Player1AimsCamera;

    /// When true, Player 2's right-stick aim also offsets the camera.
    /// Has no effect outside local co-op, or when Player 2 is dead.
    public static ConfigEntry<bool> Player2AimsCamera;

    // P2 Camera Effect Mirrors (fixes vanilla co-op bug)

    /// Mirrors finisher/riposte/grapple camera effects from P2 to the shared camera.
    /// Covers CharTrigGore triggers: 23 (heart crush), 24 (subdue die),
    /// 53 (riposte hit), 54 (riposte final), 100 (grapple dagger).
    public static ConfigEntry<bool> P2FinisherEffects;

    /// Mirrors hit quakes from P2 to the shared camera.
    /// Covers all PlayerQuake.SetQuake calls originating from P2.
    public static ConfigEntry<bool> P2HitEffects;

    /// Also applies dagger/heart execution focus to P2's camMgr.
    /// Vanilla only focuses the main player's camera.
    public static ConfigEntry<bool> P2DaggerFocus;

    /// Controls which player the camera centres on in local co-op.
    /// Midpoint = vanilla (between both); Player1 = follow P1; Player2 = follow P2.
    public static ConfigEntry<CameraPriorityMode> CameraPriority;

    // Stat Regen
    public static ConfigEntry<float> HealthRegenRate;
    public static ConfigEntry<float> StaminaRegenRate;
    public static ConfigEntry<float> ManaRegenRate;
    public static ConfigEntry<float> RageRegenRate;

    // Consumable Regen
    public static ConfigEntry<bool> HealthPotionRegenEnabled;
    public static ConfigEntry<int> HealthPotionRegenDelay;
    public static ConfigEntry<bool> FocusPotionRegenEnabled;
    public static ConfigEntry<int> FocusPotionRegenDelay;
    public static ConfigEntry<bool> RangedAmmoRegenEnabled;
    public static ConfigEntry<int> RangedAmmoRegenDelay;
    public static ConfigEntry<bool> GrayPearlRegenEnabled;
    public static ConfigEntry<int> GrayPearlRegenDelay;
    public static ConfigEntry<int> GrayPearlRegenLimit;

    // General
    public static ConfigEntry<bool> MouseCursorInversionDisabled;
    public static ConfigEntry<bool> DoNotDropSaltOnDeath;
    public static ConfigEntry<bool> SkipInvalidInventoryItems;
    public static ConfigEntry<bool> KeepItemsByName;
    public static ConfigEntry<string> SaveOnLeave;
    public const string LeaveOff = "Off";
    public const string LeavePlayer1 = "Only Player 1";
    public const string LeavePlayer2 = "Only Player 2";
    public const string LeaveBoth = "Both Players";
    public static readonly string[] LeaveModes = [LeaveOff, LeavePlayer1, LeavePlayer2, LeaveBoth];

    // Saves
    public const int MinSaveSlots = 6;
    public const int MaxSaveSlots = 36;
    public const int DefaultSaveSlots = 12;
    public static ConfigEntry<bool> EnableExtraSaveSlots;
    public static ConfigEntry<int> SaveSlots;

    // Damage
    public static ConfigEntry<float> PlayerDamageMultiplier;
    public static ConfigEntry<float> PlayerDefenseMultiplier;

    // Combat
    /// Perfect-parry window, expressed in frames at 60 fps.
    /// Default 9 = 0.15 s (vanilla).
    public static ConfigEntry<int> ParryWindowFrames;

    /// Seconds before the player can parry again.
    /// Default 1.0 (vanilla).
    public static ConfigEntry<float> ParryCooldown;

    /// Multiplier applied to the block-stamina value returned by the equipped weapon.
    /// 1 = vanilla; 2 = absorbs twice as much poise damage while blocking.
    public static ConfigEntry<float> BlockStaminaMultiplier;

    /// Multiplier applied to every harvest drop-chance roll.
    /// 1 = vanilla; 2 = double chance; values above ~10 effectively guarantee drops.
    public static ConfigEntry<float> DropRateMultiplier;

    // Keybinds (rebindable combos: keyboard modifier+key and/or gamepad modifier+button).
    // Backed by string config entries and editable in the Mod Options menu.
    public static Keybind P1AimsCameraBind;
    public static Keybind TogglePriorityBind;
    public static Keybind CyclePriorityBind;
    public static Keybind TeleportBind;

    // Debug
    public static ConfigEntry<bool> DebugInfoEnabled;

    // -- Transpiler helpers ----------------------------------------------------

    /// Adjusts a vanilla cursor angle based on mouse cursor inversion settings.
    /// When inversion is disabled, replaces the right-side constant with the left-side one,
    /// so the cursor sprite points the same direction on both halves of the screen.
    public static float CursorAngle(float vanillaAngle)
    {
        if (MouseCursorInversionDisabled?.Value != true)
            return vanillaAngle;

        const float rightSideAngle = -0.7853982f; // -π/4
        const float leftSideSubtract = 1.570796f; //  π/2

        // Right-side constant: return the combined left-side angle.
        if (Math.Abs(vanillaAngle - rightSideAngle) < 0.0001f)
            return rightSideAngle - leftSideSubtract;

        // Left-side subtractor: return 0 to cancel the subtraction.
        // Any other value passes through unchanged.
        return Math.Abs(vanillaAngle - leftSideSubtract) < 0.0001f ? 0f : vanillaAngle;
    }

    /// Returns the configured drop-rate multiplier (clamped to at least 0).
    public static float GetDropMultiplier() =>
        DropRateMultiplier?.Value is { } v and > 0f ? v : 1f;

    /// Returns the configured save slot count clamped to the supported range.
    /// Extra save slots are opt-in; when disabled the vanilla 6 slots are used.
    /// The value is read when PlayerSaveList is constructed, so changing it requires a restart.
    public static int GetSaveSlotCount()
    {
        if (EnableExtraSaveSlots?.Value != true) return MinSaveSlots;
        var value = SaveSlots?.Value ?? DefaultSaveSlots;
        if (value < MinSaveSlots) return MinSaveSlots;
        if (value > MaxSaveSlots) return MaxSaveSlots;
        return value;
    }

    public static void Bind(ConfigFile cfg)
    {
        // Stat Regen
        HealthRegenRate = cfg.Bind("Stat Regen", "Health Regen Rate", 0f,
            "HP/s regenerated while alive (0 = off).");
        StaminaRegenRate = cfg.Bind("Stat Regen", "Stamina Regen Rate", 0f,
            "Stamina/s added on top of the natural game regen (0 = off).");
        ManaRegenRate = cfg.Bind("Stat Regen", "Mana Regen Rate", 0f,
            "MP/s regenerated while alive (0 = off).");
        RageRegenRate = cfg.Bind("Stat Regen", "Rage Regen Rate", 0f,
            "Rage/s regenerated while alive (0 = off).");

        // Consumable Regen
        HealthPotionRegenEnabled = cfg.Bind("Health Potion", "Enable Regen", false,
            "Automatically refill one health potion every N seconds.");
        HealthPotionRegenDelay = cfg.Bind("Health Potion", "Regen Delay (sec)", 600,
            "Seconds between each auto-refilled health potion.");
        FocusPotionRegenEnabled = cfg.Bind("Focus Potion", "Enable Regen", false,
            "Automatically refill one focus potion every N seconds.");
        FocusPotionRegenDelay = cfg.Bind("Focus Potion", "Regen Delay (sec)", 600,
            "Seconds between each auto-refilled focus potion.");
        RangedAmmoRegenEnabled = cfg.Bind("Ranged Ammo", "Enable Regen", false,
            "Automatically add one arrow every N seconds.");
        RangedAmmoRegenDelay = cfg.Bind("Ranged Ammo", "Regen Delay (sec)", 120,
            "Seconds between each auto-refilled arrow.");
        GrayPearlRegenEnabled = cfg.Bind("Gray Pearl", "Enable Regen", false,
            "Automatically add one gray pearl every N seconds (up to the limit).");
        GrayPearlRegenDelay = cfg.Bind("Gray Pearl", "Regen Delay (sec)", 300,
            "Seconds between each auto-refilled gray pearl.");
        GrayPearlRegenLimit = cfg.Bind("Gray Pearl", "Regen Limit", 20,
            "Stop regenerating when you own this many gray pearls.");

        // General
        MouseCursorInversionDisabled = cfg.Bind("General", "Disable Mouse Cursor Inversion", true,
            "Prevents the cursor sprite from flipping when the cursor is on the left side of the screen.");
        DoNotDropSaltOnDeath = cfg.Bind("General", "No Salt Drop on Death", false,
            "Disables losing salt on death.");
        SkipInvalidInventoryItems = cfg.Bind("Inventory", "SkipInvalidInventoryItems", true,
            "Temporarily hide inventory entries with an invalid loot index while the inventory and loadout picker build their lists. Prevents a corrupt save entry from crashing the menu. The save is not modified.");

        KeepItemsByName = cfg.Bind("Inventory", "KeepItemsByName", true,
            "Store item names in the save so items stay the same when the loot catalog changes. Items missing from the catalog are kept in the save and not loaded.");

        // Saves
        SaveOnLeave = cfg.Bind("Saves", "SaveOnLeave", LeaveOff,
            new ConfigDescription("Which characters are saved when the game window is closed during gameplay.",
                new AcceptableValueList<string>(LeaveModes)));
        EnableExtraSaveSlots = cfg.Bind("Saves", "Enable Extra Save Slots", false,
            "Opt in to more than the vanilla 6 save slots. When off, the character menu behaves like vanilla. " +
            "Takes effect after restarting the game.");
        SaveSlots = cfg.Bind("Saves", "Save Slots", DefaultSaveSlots,
            new ConfigDescription(
                "Number of save slots in the Character Select menu when Enable Extra Save Slots is on (6-36). " +
                "The list scrolls when there are more slots than visible rows. " +
                "Takes effect after restarting the game.",
                new AcceptableValueRange<int>(MinSaveSlots, MaxSaveSlots)));

        // Damage
        PlayerDamageMultiplier = cfg.Bind("Damage", "Player Damage Multiplier", 1f,
            "Multiplies all outgoing player damage. 2 = double damage.");
        PlayerDefenseMultiplier = cfg.Bind("Damage", "Player Defense Multiplier", 1f,
            "Multiplies all player defense values. 2 = double defence.");

        // Combat
        ParryWindowFrames = cfg.Bind("Combat", "Parry Window (frames)", 9,
            new ConfigDescription(
                "Duration of the perfect-parry window in frames at 60 fps. Vanilla = 9 (0.15 s)."));
        ParryCooldown = cfg.Bind("Combat", "Parry Cooldown (sec)", 1f,
            new ConfigDescription(
                "Seconds the player must wait before they can parry again. Vanilla = 1.0."));
        BlockStaminaMultiplier = cfg.Bind("Combat", "Block Stamina Multiplier", 1f,
            new ConfigDescription(
                "Multiplier on block-stamina (poise damage reduction while blocking). " +
                "1 = vanilla; 2 = blocks absorb twice as much poise damage."));
        DropRateMultiplier = cfg.Bind("Loot", "Drop Rate Multiplier", 1f,
            new ConfigDescription(
                "Multiplier applied to every harvest item drop-chance roll. " +
                "1 = vanilla; 2 = doubled chance; high values (~10+) near-guarantee drops."));

        // Keybinds (rebindable combos via Mod Options). Format "KbMod|KbKey|PadMod|PadButton";
        // gamepad codes: RS=-29, LS=-28, LB=-20, LT=-21, RT=-19, Y=-17.
        P1AimsCameraBind = new Keybind(cfg.Bind("Keybinds", "P1 Aims Camera", "None|F1|-29|-20",
            "Toggle 'Player1 Aims Camera'. Default keyboard F1, gamepad RS+LB."));
        TogglePriorityBind = new Keybind(cfg.Bind("Keybinds", "Toggle Camera Priority", "None|F2|-29|-21",
            "Toggle camera priority for the pressing player. Default keyboard F2, gamepad RS+LT."));
        CyclePriorityBind = new Keybind(cfg.Bind("Keybinds", "Cycle Camera Priority", "None|F3|-29|-19",
            "Cycle camera priority Midpoint -> P1 -> P2. Default keyboard F3, gamepad RS+RT."));
        TeleportBind = new Keybind(cfg.Bind("Keybinds", "Teleport To Partner", "LeftShift|T|-28|-17",
            "Teleport to your co-op partner. Default keyboard Shift+T, gamepad LS+Y."));

        // Debug
        DebugInfoEnabled = cfg.Bind("Debug", "Show Debug Info", false,
            "Draws regen timer values on screen.");

        // Co-op
        P2CanTriggerDoors = cfg.Bind("Co-op", "P2 Can Trigger Doors", true,
            "When enabled, Player 2 can walk through layer-change doors independently. " +
            "Player 1 is teleported to Player 2's destination instead of P2 being snapped back.");
        SuppressMenuTeleport = cfg.Bind("Co-op", "Suppress Menu Teleport", true,
            "When enabled, opening a menu (inventory, map, etc.) will not teleport " +
            "the menu-opener to their coop partner.");

        // Camera
        Player1AimsCamera = cfg.Bind("Camera", "Player1 Aims Camera", true,
            "When true (vanilla), Player 1's right stick pans the camera while aiming. " +
            "Set false to prevent P1's aim from moving the view.");
        Player2AimsCamera = cfg.Bind("Camera", "Player2 Aims Camera", false,
            "When true, Player 2's right stick also pans the shared camera while aiming.");
        CameraPriority = cfg.Bind("Camera", "Camera Priority", CameraPriorityMode.Midpoint,
            "Controls which player the co-op camera centres on.\n" +
            " Midpoint, vanilla: halfway between both players.\n" +
            " Player1, camera follows Player 1.\n Player2, camera follows Player 2.");
        Player1MovesCameraWhenAiming = cfg.Bind("Camera", "P1 Moves Camera When Aiming", false,
            "When true, aiming a bow moves the camera toward the aim direction.\n" +
            "False keeps the camera fixed on the player.");
        Player2MovesCameraWhenAiming = cfg.Bind("Camera", "P2 Moves Camera When Aiming", false,
            "When true, aiming a bow moves the camera toward the aim direction.\n" +
            "False keeps the camera fixed on the player.");

        // P2 Camera Effect Mirrors
        P2FinisherEffects = cfg.Bind("Camera", "P2 Finisher Effects", true,
            "Mirrors finisher/riposte/grapple camera zoom from P2 to the shared camera. " +
            "Vanilla applies these only to P1. Automatically disabled in splitscreen.");
        P2HitEffects = cfg.Bind("Camera", "P2 Hit Effects", true,
            "Mirrors hit quake from P2 to the shared camera. " +
            "Vanilla applies these only to the attacker's camera.");
        P2DaggerFocus = cfg.Bind("Camera", "P2 Dagger Focus", true,
            "Also applies dagger/heart execution camera focus to P2's camera. " +
            "Vanilla only focuses the main player's camera.");

    }
}
