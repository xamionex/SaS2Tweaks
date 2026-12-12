using System;
using System.Collections.Generic;
using HarmonyLib;
using LootHero.loot;
using ProjectMage.player;
using ProjectMage.player.menu.levels;

namespace SaS2Tweaks;

[HarmonyPatch]
internal static class InventoryGuard
{
    private sealed class Frame
    {
        public List<PlayerItem> Items;
        public readonly List<KeyValuePair<int, PlayerItem>> Hidden =
            new List<KeyValuePair<int, PlayerItem>>();
    }

    private static readonly Stack<Frame> Frames = new Stack<Frame>();

    [HarmonyPatch(typeof(LevelInventory), "CreateList")]
    [HarmonyPrefix]
    private static void Inventory_CreateList_Prefix(LevelInventory __instance)
    {
        Begin(__instance.player);
    }

    [HarmonyPatch(typeof(LevelInventory), "CreateList")]
    [HarmonyPostfix]
    private static void Inventory_CreateList_Postfix()
    {
        Restore();
    }

    [HarmonyPatch(typeof(LevelInventory), "CreateList")]
    [HarmonyFinalizer]
    private static Exception Inventory_CreateList_Finalizer(Exception __exception)
    {
        Restore();
        return __exception;
    }

    [HarmonyPatch(typeof(LevelInventoryPicker), "CreateList")]
    [HarmonyPrefix]
    private static void Picker_CreateList_Prefix(LevelInventoryPicker __instance)
    {
        Begin(__instance.player);
    }

    [HarmonyPatch(typeof(LevelInventoryPicker), "CreateList")]
    [HarmonyPostfix]
    private static void Picker_CreateList_Postfix()
    {
        Restore();
    }

    [HarmonyPatch(typeof(LevelInventoryPicker), "CreateList")]
    [HarmonyFinalizer]
    private static Exception Picker_CreateList_Finalizer(Exception __exception)
    {
        Restore();
        return __exception;
    }

    private static void Begin(Player player)
    {
        var frame = new Frame();
        Frames.Push(frame);

        try
        {
            if (GlobalSettings.SkipInvalidInventoryItems == null ||
                !GlobalSettings.SkipInvalidInventoryItems.Value)
                return;
            if (LootCatalog.lootDef == null || LootCatalog.lootDef.Count == 0)
                return;
            if (player?.equipment?.invItem == null || player.equipment.invItem.Count == 0)
                return;

            frame.Items = player.equipment.invItem;
            PlayerItem placeholder = null;

            for (int i = 0; i < frame.Items.Count; i++)
            {
                PlayerItem item = frame.Items[i];
                if (item != null && item.lootIdx >= 0 && item.lootIdx < LootCatalog.lootDef.Count)
                    continue;

                if (placeholder == null)
                {
                    placeholder = new PlayerItem(0);
                    placeholder.count = 0;
                    placeholder.stockPiled = true;
                }

                frame.Hidden.Add(new KeyValuePair<int, PlayerItem>(i, item));
                frame.Items[i] = placeholder;
                Warn("Skipping invalid inventory item in slot " + i + " (lootIdx " +
                     (item != null ? item.lootIdx.ToString() : "null") + ").");
            }
        }
        catch (Exception ex)
        {
            Warn("Inventory guard failed: " + ex.Message);
            RestoreFrame(frame);
        }
    }

    private static void Restore()
    {
        if (Frames.Count == 0)
            return;

        Frame frame = Frames.Pop();
        RestoreFrame(frame);
    }

    private static void RestoreFrame(Frame frame)
    {
        if (frame == null || frame.Items == null)
            return;

        for (int i = frame.Hidden.Count - 1; i >= 0; i--)
        {
            KeyValuePair<int, PlayerItem> entry = frame.Hidden[i];
            if (entry.Key >= 0 && entry.Key < frame.Items.Count)
                frame.Items[entry.Key] = entry.Value;
        }

        frame.Hidden.Clear();
        frame.Items = null;
    }

    private static void Warn(string message)
    {
        SaS2Tweaks.Instance?.Log.LogWarning("[Tweaks] " + message);
    }
}
