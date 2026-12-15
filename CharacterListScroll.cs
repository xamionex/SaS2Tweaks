using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Chronicler.dialog;
using Common;
using HarmonyLib;
using Menumancer.UIFormat;
using Menumancer.UIFormat.UIDefs;
using ProjectMage;
using ProjectMage.character;
using ProjectMage.config;
using ProjectMage.gamestate;
using ProjectMage.player;
using ProjectMage.player.menu;
using ProjectMage.player.menu.levels;
using ProjectMage.storage;
using Skellingtons.character.draw;

namespace SaS2Tweaks;

/// Adds scrolling and slot number labels to the Character Select list when extra save slots are enabled.
/// Scrolling matches Mod Options / DevTools: wheel scrolls the viewport, edge bands auto-scroll,
/// and a scrollbar indicator shows position.
[HarmonyPatch]
internal static class CharacterListScroll
{
    private const int SlotNumberTextBase = 19;
    private const int EdgeRepeatMs = 140;

    private sealed class ListState
    {
        public int TopSlot;
        public int SelectedSlot;
        public int VisibleRows = 6;
        public bool LabelsAdded;
        public bool EdgeScrolling;
        public int EdgeNextMs;
        public int LastSelectedSlot = -1;
        public bool HasBounds;
        public Rectangle ListRect;
        public Rectangle[] RowRects;
        public float LastAlpha = 1f;
        public float LastScale = 1f;
    }

    private static readonly ConditionalWeakTable<LevelCharList, ListState> States =
        new ConditionalWeakTable<LevelCharList, ListState>();

    private static readonly System.Reflection.MethodInfo StartHomeTransitionMethod =
        AccessTools.Method(typeof(GameSession), "StartHomeTransition");

    private static void StartHomeTransition()
    {
        StartHomeTransitionMethod?.Invoke(GameSessionMgr.gameSession, null);
    }

    private static ListState GetState(LevelCharList level)
    {
        return States.GetValue(level, l =>
        {
            var state = new ListState();
            var rows = CountRowComponents(l);
            if (rows > 0) state.VisibleRows = rows;
            state.RowRects = new Rectangle[state.VisibleRows];
            return state;
        });
    }

    private static int CountRowComponents(LevelCharList level)
    {
        var screen = level?.screen;
        if (screen?.uiComponent == null) return 0;
        var count = 0;
        for (var i = 0; i < screen.uiComponent.Count; i++)
            if (screen.uiComponent[i].type == UIDefCatalog.TYPE_CHARLIST_CHAR) count++;
        return count;
    }

    private static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    private static bool ExtraSlotsEnabled => GlobalSettings.EnableExtraSaveSlots?.Value == true;

    private static int MaxTop(LevelCharList level, ListState state)
    {
        if (!ExtraSlotsEnabled) return 0;
        var total = level.player.playerSaveList.playerSave.Length;
        return Math.Max(0, total - state.VisibleRows);
    }

    private static void SyncSelectedRow(LevelCharList level, ListState state)
    {
        var row = state.SelectedSlot - state.TopSlot;
        level.selComponent = row >= 0 && row < state.VisibleRows ? row : 0;
    }

    private static void EnsureSelectedVisible(LevelCharList level, ListState state)
    {
        var total = level.player.playerSaveList.playerSave.Length;
        if (total <= 0) return;
        state.SelectedSlot = Clamp(state.SelectedSlot, 0, total - 1);
        var maxTop = MaxTop(level, state);
        state.TopSlot = Clamp(state.TopSlot, 0, maxTop);
        if (state.SelectedSlot < state.TopSlot)
            state.TopSlot = state.SelectedSlot;
        else if (state.SelectedSlot >= state.TopSlot + state.VisibleRows)
            state.TopSlot = state.SelectedSlot - state.VisibleRows + 1;
        state.TopSlot = Clamp(state.TopSlot, 0, maxTop);
        SyncSelectedRow(level, state);
    }

    private static void ScrollViewport(LevelCharList level, ListState state, int delta)
    {
        var maxTop = MaxTop(level, state);
        if (maxTop <= 0) return;
        state.TopSlot = Clamp(state.TopSlot + delta, 0, maxTop);
        state.EdgeNextMs = unchecked(Environment.TickCount + EdgeRepeatMs);
        SyncSelectedRow(level, state);
    }

    private static void UpdateEdgeScroll(LevelCharList level, ListState state)
    {
        state.EdgeScrolling = false;

        var maxTop = MaxTop(level, state);
        if (maxTop <= 0 || !state.HasBounds || !MouseMgr.isActive || level.frozen)
        {
            state.EdgeNextMs = 0;
            return;
        }

        var mouse = MouseMgr.mLoc;
        var rect = state.ListRect;
        if (mouse.X <= rect.X || mouse.X >= rect.Right || mouse.Y <= rect.Y || mouse.Y >= rect.Bottom)
        {
            state.EdgeNextMs = 0;
            return;
        }

        var rowHeight = rect.Height / (float)Math.Max(1, state.VisibleRows);
        var band = Math.Max(16f, rowHeight * 1.5f);
        var dir = 0;
        if (mouse.Y >= rect.Y && mouse.Y <= rect.Y + band)
            dir = -1;
        else if (mouse.Y >= rect.Bottom - band && mouse.Y <= rect.Bottom)
            dir = 1;

        if (dir == 0)
        {
            state.EdgeNextMs = 0;
            return;
        }

        state.EdgeScrolling = true;
        var now = Environment.TickCount;
        if (unchecked(now - state.EdgeNextMs) >= 0)
        {
            state.TopSlot = Clamp(state.TopSlot + dir, 0, maxTop);
            state.EdgeNextMs = unchecked(now + EdgeRepeatMs);
            SyncSelectedRow(level, state);
        }
    }

    [HarmonyPatch(typeof(LevelCharList), nameof(LevelCharList.Activate))]
    [HarmonyPostfix]
    private static void Activate_Postfix(LevelCharList __instance)
    {
        var state = GetState(__instance);
        state.TopSlot = 0;
        state.SelectedSlot = 0;
        state.LastSelectedSlot = -1;
        state.EdgeScrolling = false;
        state.EdgeNextMs = 0;
        state.HasBounds = false;
        if (state.RowRects == null || state.RowRects.Length != state.VisibleRows)
            state.RowRects = new Rectangle[state.VisibleRows];

        if (ExtraSlotsEnabled)
            EnsureNumberLabels(__instance, state);

        EnsureTextCapacity(__instance.text, state.LabelsAdded ? SlotNumberTextBase + state.VisibleRows : 19);
        SyncSelectedRow(__instance, state);
        RefreshRows(__instance, state);
    }

    [HarmonyPatch(typeof(LevelCharList), nameof(LevelCharList.Update))]
    [HarmonyPrefix]
    private static bool Update_Prefix(LevelCharList __instance, Character character, float frameTime)
    {
        var state = GetState(__instance);
        var saves = __instance.player.playerSaveList.playerSave;
        var total = saves.Length;
        if (total <= 0) return false;

        if (state.SelectedSlot < 0 || state.SelectedSlot >= total)
            state.SelectedSlot = 0;

        // Wheel scrolls the viewport, matching Mod Options / DevTools. With no scrolling possible
        // it keeps vanilla behavior and moves the selection instead.
        if (__instance.player.ID == 0 && (MouseMgr.isScrollUp || MouseMgr.isScrollDown))
        {
            var down = MouseMgr.isScrollUp;
            MouseMgr.isScrollUp = false;
            MouseMgr.isScrollDown = false;
            if (MaxTop(__instance, state) > 0)
                ScrollViewport(__instance, state, down ? 1 : -1);
            else
                MoveSelection(__instance, state, down ? 1 : -1);
        }

        UpdateEdgeScroll(__instance, state);

        if (state.SelectedSlot != state.LastSelectedSlot)
        {
            state.LastSelectedSlot = state.SelectedSlot;
            EnsureSelectedVisible(__instance, state);
        }

        HandleInput(__instance, state, frameTime);

        RefreshRows(__instance, state);

        for (var row = 0; row < state.VisibleRows; row++)
        {
            var slot = state.TopSlot + row;
            if (slot >= 0 && slot < total && saves[slot].exists)
                saves[slot].Update(frameTime);
        }

        return false;
    }

    [HarmonyPatch(typeof(UIDefCharListChar), nameof(UIDefCharListChar.Draw))]
    [HarmonyPrefix]
    private static bool CharListCharDraw_Prefix(Texture2D interfaceTex, Vector2 loc, float scale,
        UIComponent uiComponent, float alpha)
    {
        var levelBase = uiComponent.screen.level;
        if (!(levelBase is LevelCharList level)) return true;

        var state = GetState(level);
        var y = loc.Y + uiComponent.GetFloatData(1) * scale;
        var x = loc.X + uiComponent.GetFloatData(0) * scale;
        var height = uiComponent.GetFloatData(3) * scale;
        var width = uiComponent.GetFloatData(2) * scale;
        var charWidth = uiComponent.GetFloatData(9) * scale;

        var row = 0;
        var componentIdx = level.GetComponentIdx(uiComponent.name);
        for (var i = 0; i < level.selComponentIdx.Count; i++)
            if (level.selComponentIdx[i] == componentIdx) row = i;

        RecordRowRect(state, row, new Rectangle((int)x, (int)y, (int)width, (int)height), scale, alpha);
        var slot = state.TopSlot + row;

        UIRender.DrawRect(new Rectangle((int)x, (int)y, (int)charWidth, (int)height),
            uiComponent.GetFloatData(6) * alpha, uiComponent.GetIntData(4), uiComponent.GetFloatData(5), scale,
            interfaceTex);
        UIRender.DrawRect(new Rectangle((int)(x + charWidth), (int)y, (int)(width - charWidth), (int)height),
            uiComponent.GetFloatData(6) * alpha, uiComponent.GetIntData(4), uiComponent.GetFloatData(5), scale,
            interfaceTex);

        if (state.SelectedSlot == slot)
        {
            UIRender.DrawRect(new Rectangle((int)x, (int)y, (int)width, (int)height),
                uiComponent.GetFloatData(8) * alpha, uiComponent.GetIntData(7), uiComponent.GetFloatData(5), scale,
                interfaceTex);
        }

        var saves = level.player.playerSaveList.playerSave;
        if (slot >= 0 && slot < saves.Length && saves[slot].exists)
        {
            var oldDepth = ScrollManager.cannedDepth[0];
            const float depthScale = 0.005f;
            var viewport = new Vector2(Game1.Instance.GraphicsDevice.Viewport.Width,
                Game1.Instance.GraphicsDevice.Viewport.Height);
            CharPhysicsSetSkirtDraw.SetProjection(viewport);
            CharPhysicsSetClothDraw.SetProjection(viewport);
            ScrollManager.cannedDepth[0] = height * depthScale;
            saves[slot].Draw(new Vector2(x + charWidth * 0.5f, y + height * 0.96f), height * depthScale);
            ScrollManager.cannedDepth[0] = oldDepth;
        }

        HandleRowMouseHover(level, state, row, new Rectangle((int)x, (int)y, (int)width, (int)height));
        return false;
    }

    [HarmonyPatch(typeof(LevelBase), nameof(LevelBase.Draw))]
    [HarmonyPostfix]
    private static void LevelBaseDraw_Postfix(LevelBase __instance)
    {
        if (!(__instance is LevelCharList level)) return;
        var state = GetState(level);
        var total = level.player?.playerSaveList?.playerSave?.Length ?? 0;
        var maxTop = MaxTop(level, state);
        if (total <= state.VisibleRows || maxTop <= 0 || !state.HasBounds || state.LastAlpha <= 0f) return;

        var rect = state.ListRect;
        var scale = state.LastScale > 0f ? state.LastScale : 1f;
        var trackHeight = rect.Height;
        var thumbHeight = Math.Max((int)(8f * scale), trackHeight * state.VisibleRows / total);
        var remaining = Math.Max(1, total - state.VisibleRows);
        var thumbY = rect.Y + (trackHeight - thumbHeight) * Clamp(state.TopSlot, 0, maxTop) / remaining;
        var trackX = rect.Right + Math.Max(2, (int)(3f * scale));
        var thumbWidth = Math.Max(2, (int)(2f * scale));
        SpriteTools.sprite.Draw(Game1.nullTex, new Rectangle(trackX, thumbY, thumbWidth, thumbHeight),
            new Color(1f, 1f, 1f, 0.35f * state.LastAlpha));
    }

    private static void RecordRowRect(ListState state, int row, Rectangle rect, float scale, float alpha)
    {
        if (state.RowRects == null || state.RowRects.Length != state.VisibleRows)
            state.RowRects = new Rectangle[state.VisibleRows];
        if (row < 0 || row >= state.RowRects.Length) return;
        state.RowRects[row] = rect;

        var minX = rect.X;
        var minY = rect.Y;
        var maxX = rect.Right;
        var maxY = rect.Bottom;
        for (var i = 0; i < state.RowRects.Length; i++)
        {
            var r = state.RowRects[i];
            if (r.Width <= 0 || r.Height <= 0) return;
            if (r.X < minX) minX = r.X;
            if (r.Y < minY) minY = r.Y;
            if (r.Right > maxX) maxX = r.Right;
            if (r.Bottom > maxY) maxY = r.Bottom;
        }

        state.ListRect = new Rectangle(minX, minY, Math.Max(1, maxX - minX), Math.Max(1, maxY - minY));
        state.HasBounds = true;
        state.LastScale = scale;
        state.LastAlpha = alpha;
    }

    private static void HandleRowMouseHover(LevelCharList level, ListState state, int row, Rectangle rect)
    {
        if (level.player.ID != 0 || !MouseMgr.isActive || level.frozen) return;

        var mouse = MouseMgr.mLoc;
        if (mouse.X <= rect.X || mouse.X >= rect.Right || mouse.Y <= rect.Y || mouse.Y >= rect.Bottom) return;

        var click = MouseMgr.isLeftClick || MouseMgr.isRightClick || MouseMgr.isMiddleClick;
        if (!click && MouseMgr.moveFrame <= 0f && !state.EdgeScrolling) return;

        var slot = state.TopSlot + row;
        var saves = level.player.playerSaveList.playerSave;
        if (slot < 0 || slot >= saves.Length) return;

        if (state.SelectedSlot != slot)
        {
            state.SelectedSlot = slot;
            level.PlaySelect();
            SyncSelectedRow(level, state);
        }

        level.player.menu.mouseInRect = true;
        if (MouseMgr.isLeftClick) level.queueClick = true;
        if (MouseMgr.isRightClick) level.queueRightClick = true;
    }

    private static void EnsureNumberLabels(LevelCharList level, ListState state)
    {
        if (!ExtraSlotsEnabled) return;
        var screen = level?.screen;
        if (screen?.uiComponent == null) return;

        var rowComponents = new List<UIComponent>();
        UIComponent template = null;
        for (var i = 0; i < screen.uiComponent.Count; i++)
        {
            var component = screen.uiComponent[i];
            if (component.type == UIDefCatalog.TYPE_CHARLIST_CHAR)
                rowComponents.Add(component);
            else if (template == null && component.type == UIDefCatalog.TYPE_LABEL &&
                     component.name == "Character Name")
                template = component;
        }

        if (rowComponents.Count > 0) state.VisibleRows = rowComponents.Count;
        if (state.LabelsAdded) return;

        if (template == null)
        {
            for (var i = 0; i < screen.uiComponent.Count && template == null; i++)
                if (screen.uiComponent[i].type == UIDefCatalog.TYPE_LABEL) template = screen.uiComponent[i];
        }

        if (template == null || rowComponents.Count == 0)
        {
            SaS2Tweaks.Instance?.Log?.LogWarning("[MoreSaveSlots] Character Select label template not found.");
            return;
        }

        for (var row = 0; row < rowComponents.Count; row++)
        {
            var labelName = "Tweaks Slot Number " + (row + 1);
            var alreadyExists = false;
            for (var i = 0; i < screen.uiComponent.Count; i++)
                if (screen.uiComponent[i].name == labelName) { alreadyExists = true; break; }
            if (alreadyExists) continue;

            var label = new UIComponent(template, screen);
            label.name = labelName;
            label.screen = screen;

            var rect = rowComponents[row].GetRect();
            SetInt(label, 6, SlotNumberTextBase + row);
            SetString(label, 5, "");
            SetFloat(label, 0, rect.X + 5f);
            SetFloat(label, 1, rect.Y + 2f);
            SetFloat(label, 2, 48f);
            SetFloat(label, 3, 31f);
            SetInt(label, 4, 0);
            SetBool(label, 7, false);
            SetBool(label, 11, false);
            SetBool(label, 12, false);

            screen.uiComponent.Add(label);
        }

        state.LabelsAdded = true;
    }

    private static void SetInt(UIComponent component, int fieldId, int value)
    {
        var field = component.GetField(fieldId);
        if (field != null) field.iData = value;
    }

    private static void SetFloat(UIComponent component, int fieldId, float value)
    {
        var field = component.GetField(fieldId);
        if (field != null) field.fData = value;
    }

    private static void SetBool(UIComponent component, int fieldId, bool value)
    {
        var field = component.GetField(fieldId);
        if (field != null) field.bData = value;
    }

    private static void SetString(UIComponent component, int fieldId, string value)
    {
        var field = component.GetField(fieldId);
        if (field != null) field.strData = value;
    }

    private static void EnsureTextCapacity(List<StringBuilder> text, int count)
    {
        if (text == null) return;
        while (text.Count < count) text.Add(new StringBuilder());
    }

    private static void SetText(List<StringBuilder> text, int index, string value)
    {
        if (text == null) return;
        while (text.Count <= index) text.Add(new StringBuilder());
        var builder = text[index];
        if (builder == null)
        {
            text[index] = new StringBuilder(value);
            return;
        }
        if (builder.ToString() == value) return;
        builder.Clear();
        builder.Append(value);
    }

    private static void RefreshRows(LevelCharList level, ListState state)
    {
        var text = level.text;
        if (text == null || text.Count == 0) return;

        var saves = level.player.playerSaveList.playerSave;
        var total = saves.Length;
        state.TopSlot = Clamp(state.TopSlot, 0, MaxTop(level, state));
        EnsureTextCapacity(text, state.LabelsAdded ? SlotNumberTextBase + state.VisibleRows : 19);

        for (var row = 0; row < state.VisibleRows; row++)
        {
            var slot = state.TopSlot + row;
            var nameIdx = 1 + row * 3;
            var levelIdx = 2 + row * 3;
            var timeIdx = 3 + row * 3;
            var numberIdx = SlotNumberTextBase + row;

            if (slot >= 0 && slot < total)
            {
                var save = saves[slot];
                if (save.exists)
                {
                    var ngSuffix = save.flags.ngLevel > 1
                        ? "\u02ef (NG+" + save.flags.ngLevel + ")\u02f0"
                        : save.flags.ngLevel > 0 ? "\u02ef (NG+)\u02f0" : "";
                    SetText(text, nameIdx, (save.name ?? "") + ngSuffix);
                    SetText(text, levelIdx, DialogMgr.GetLocStr(808) + " " + save.stats.level);
                    SetText(text, timeIdx, PlayerStats.GetTimePlayedStr(save.stats.timePlayed));
                }
                else
                {
                    SetText(text, nameIdx, "-");
                    SetText(text, levelIdx, "-");
                    SetText(text, timeIdx, "-");
                }
                if (state.LabelsAdded) SetText(text, numberIdx, (slot + 1).ToString());
            }
            else
            {
                SetText(text, nameIdx, "-");
                SetText(text, levelIdx, "-");
                SetText(text, timeIdx, "-");
                if (state.LabelsAdded) SetText(text, numberIdx, "");
            }
        }
    }

    private static void MoveSelection(LevelCharList level, ListState state, int delta)
    {
        level.PlaySelect();

        var total = level.player.playerSaveList.playerSave.Length;
        if (total <= 0) return;

        var next = (state.SelectedSlot + delta) % total;
        if (next < 0) next += total;
        state.SelectedSlot = next;
        state.LastSelectedSlot = next;
        EnsureSelectedVisible(level, state);
    }

    private static void HandleInput(LevelCharList level, ListState state, float frameTime)
    {
        if (!level.CanInput()) return;

        if (level.player.keys.keyUp)
            MoveSelection(level, state, -1);
        if (level.player.keys.keyDown)
            MoveSelection(level, state, 1);

        if (level.player.keys.keyCancel)
        {
            level.PlayCancel();
            level.Deactivate();
            level.player.playerSaveList.activeDataIdx = -1;
            level.player.menu.GetLevelByScreen(25).Activate();
        }

        if (level.player.keys.keyAccept)
        {
            var slot = state.SelectedSlot;
            if (slot <= -1 || slot >= level.player.playerSaveList.playerSave.Length)
                return;

            level.PlayAccept();
            if (!Monitor.TryEnter(level.player.playerSaveList.playerSaveSemaphore, 1000))
                return;

            try
            {
                if (level.player.playerSaveList.playerSave[slot].exists)
                {
                    level.player.playerSaveList.activeDataIdx = slot;
                    if (PlayerMgr.player[0].active && PlayerMgr.player[0].inputProfile.gamepadIdx > -1 &&
                        PlayerMgr.player[1].active && PlayerMgr.player[1].inputProfile.gamepadIdx > -1)
                    {
                        var player = PlayerMgr.player[1 - level.player.ID];
                        if (player.menu.GetLevelByScreen(29).IsActive() &&
                            player.playerSaveList.activeDataIdx == level.player.playerSaveList.activeDataIdx)
                        {
                            var levelModalNotification =
                                (LevelModalNotification)level.player.menu.GetLevelByScreen(52);
                            levelModalNotification.SetNotification(LocStrings.GetLocStr(492),
                                LocStrings.GetLocStr(858), 24);
                            levelModalNotification.Activate();
                            level.frozen = true;
                        }
                        else if (player.menu.GetLevelByScreen(29).IsActive())
                        {
                            player.menu.GetLevelByScreen(29).Deactivate();
                            player.menu.GetLevelByScreen(24).Deactivate();
                            player.menu.GetLevelByScreen(18).Deactivate();
                            StartHomeTransition();
                            if (Monitor.TryEnter(level.player.playerSaveList.playerSaveSemaphore, 1000))
                            {
                                try
                                {
                                    ((LevelMenuWaiting)level.player.menu.GetLevelByScreen(29)).parentLevel = 24;
                                    GameSessionMgr.TransitionCoopPlayers();
                                }
                                finally
                                {
                                    Monitor.Exit(level.player.playerSaveList.playerSaveSemaphore);
                                }
                            }
                            StorageJobMgr.SaveLastChar(level.player.inputProfile.gamepadIdx,
                                level.player.playerSaveList.activeDataIdx);
                            StorageJobMgr.SaveLastChar(player.inputProfile.gamepadIdx,
                                player.playerSaveList.activeDataIdx);
                            level.Deactivate();
                        }
                        else
                        {
                            var levelMenuWaiting = (LevelMenuWaiting)level.player.menu.GetLevelByScreen(29);
                            levelMenuWaiting.parentLevel = 24;
                            levelMenuWaiting.Activate();
                        }
                    }
                    else
                    {
                        var levelMidChoice = (LevelMidChoice)level.player.menu.GetLevelByScreen(26);
                        levelMidChoice.SetChoice(3, DialogMgr.GetLocStr(1108), DialogMgr.GetLocStr(1121),
                            DialogMgr.GetLocStr(834));
                        levelMidChoice.Activate();
                        var player2 = PlayerMgr.player[1 - level.player.ID];
                        if (player2.active)
                        {
                            player2.menu.CloseAll();
                            player2.active = false;
                            player2.inputProfile.gamepadIdx = -1;
                        }
                    }
                    level.frozen = true;
                }
                return;
            }
            finally
            {
                Monitor.Exit(level.player.playerSaveList.playerSaveSemaphore);
            }
        }

        if (level.player.keys.keyYOption)
        {
            var slot = state.SelectedSlot;
            if (slot <= -1 || slot >= level.player.playerSaveList.playerSave.Length ||
                !Monitor.TryEnter(level.player.playerSaveList.playerSaveSemaphore, 1000)) return;

            try
            {
                if (level.player.playerSaveList.playerSave[slot].exists)
                {
                    var player3 = PlayerMgr.player[1 - level.player.ID];
                    if (player3.active && player3.inputProfile.gamepadIdx > -1)
                    {
                        var levelModalNotification2 =
                            (LevelModalNotification)level.player.menu.GetLevelByScreen(52);
                        levelModalNotification2.SetNotification(LocStrings.GetLocStr(490),
                            LocStrings.GetLocStr(858), 24);
                        levelModalNotification2.Activate();
                    }
                    else
                    {
                        level.PlayAccept();
                        level.player.playerSaveList.activeDataIdx = slot;
                        var levelMidChoice2 = (LevelMidChoice)level.player.menu.GetLevelByScreen(26);
                        levelMidChoice2.SetChoice(4, DialogMgr.GetLocStr(867), DialogMgr.GetLocStr(1121),
                            DialogMgr.GetLocStr(834));
                        levelMidChoice2.Activate();
                    }
                    level.frozen = true;
                }
            }
            finally
            {
                Monitor.Exit(level.player.playerSaveList.playerSaveSemaphore);
            }
        }
    }
}
