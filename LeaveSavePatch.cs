using System;
using System.Threading;
using HarmonyLib;
using ProjectMage;
using ProjectMage.gamestate;
using ProjectMage.player;

namespace SaS2Tweaks;

/// The game saves when you quit through its menus, but closing the window during gameplay saves nothing.
[HarmonyPatch]
internal static class LeaveSavePatch
{
    private const int SaveJob = 0;
    private const int WaitStepMs = 50;
    private const int WaitSteps = 100;

    [HarmonyPatch(typeof(Game1), "OnExiting")]
    [HarmonyPrefix]
    private static void OnExiting_Prefix()
    {
        var mode = GlobalSettings.SaveOnLeave?.Value;
        if (mode is null or GlobalSettings.LeaveOff || GameState.state != 1) return;

        try
        {
            WaitForRunningJob();
            var main = AccessTools.Method(typeof(PlayerMgr), "GetMainPlayer").Invoke(null, null) as Player;
            if (mode != GlobalSettings.LeavePlayer2)
                Save(main);
            if (mode != GlobalSettings.LeavePlayer1 &&
                (bool)AccessTools.Method(typeof(PlayerMgr), "IsLocalCoopMode").Invoke(null, null))
                Save(AccessTools.Method(typeof(PlayerMgr), "GetLocalCoopPlayer").Invoke(null, null) as Player);
        }
        catch (Exception ex)
        {
            SaS2Tweaks.Instance?.Log.LogError("[Tweaks] Could not save while closing the game: " + ex);
        }
    }

    private static void WaitForRunningJob()
    {
        var manager = AccessTools.TypeByName("ProjectMage.storage.StorageJobMgr");
        var working = AccessTools.Field(manager, "jobWorking");
        var busy = AccessTools.Field(manager, "busy");
        for (var i = 0; i < WaitSteps && ((bool)working.GetValue(null) || (bool)busy.GetValue(null)); i++)
            Thread.Sleep(WaitStepMs);
    }

    // The game queues saves for a worker thread that would not be started again, so the job is run right here.
    private static void Save(Player player)
    {
        if (player?.playerSaveList is not { activeDataIdx: > -1 } list) return;

        var type = AccessTools.TypeByName("ProjectMage.storage.StorageJob");
        var job = AccessTools.Constructor(type, [typeof(int), typeof(int), typeof(int), typeof(Player)])
            .Invoke([SaveJob, player.ID, list.activeDataIdx, player]);
        AccessTools.Method(type, "Process").Invoke(job, null);
        SaS2Tweaks.Instance?.Log.LogInfo("[Tweaks] Saved player " + (player.ID + 1) + " while closing the game.");
    }
}
