using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimWorldLLM
{
    /// <summary>Loads a save at launch with nobody at the screen: on the main menu's first frame drawn with no long
    /// event pending (play data loaded), once per process. Without -rimworldllm-load nothing happens.</summary>
    [HarmonyPatch(typeof(MainMenuDrawer), nameof(MainMenuDrawer.MainMenuOnGUI))]
    public static class Patch_LaunchLoad
    {
        static bool _done;
        /// <summary>Set when this launch loaded a save and asked for speed 1; the loaded game's LoadGame takes it.</summary>
        internal static bool UnpausePending;

        [HarmonyPostfix]
        public static void Postfix()
        {
            if (_done) return;
            if (Current.ProgramState != ProgramState.Entry || LongEventHandler.AnyEventNowOrWaiting) return;
            _done = true;
            try
            {
                var req = LaunchLoad.Parse(Environment.GetCommandLineArgs());
                if (req.Load == null) return;
                var saves = new List<KeyValuePair<string, DateTime>>();
                foreach (var f in new DirectoryInfo(GenFilePaths.SavedGamesFolderPath).GetFiles("*.rws"))
                    saves.Add(new KeyValuePair<string, DateTime>(Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTimeUtc));
                string name = LaunchLoad.Pick(req.Load, saves);
                if (name == null)
                {
                    Log.Error("[RimWorldLLM] launch load: no save fits '" + req.Load + "' in " + GenFilePaths.SavedGamesFolderPath + " (" + saves.Count + " saves)");
                    return;
                }
                Log.Message("[RimWorldLLM] launch load: loading '" + name + "'" + (req.Unpause ? ", speed 1 once loaded" : ""));
                UnpausePending = req.Unpause;
                GameDataSaveLoader.LoadGame(name);
            }
            catch (Exception e) { Log.Error("[RimWorldLLM] launch load failed: " + e); }
        }
    }

    /// <summary>-rimworldllm-unpause: once the loaded game has finished loading, speed 1. A postfix on Game.LoadGame
    /// queues it after the game's own pause-on-load (queued inside LoadGame), so speed 1 runs last.</summary>
    [HarmonyPatch(typeof(Game), nameof(Game.LoadGame))]
    public static class Patch_LaunchUnpause
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            if (!Patch_LaunchLoad.UnpausePending) return;
            Patch_LaunchLoad.UnpausePending = false;
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                try
                {
                    if (Find.TickManager == null) return;
                    Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
                    Log.Message("[RimWorldLLM] launch load: unpaused at speed 1");
                }
                catch (Exception e) { Log.Error("[RimWorldLLM] launch unpause failed: " + e); }
            });
        }
    }
}
