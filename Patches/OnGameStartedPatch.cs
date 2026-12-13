using AmongUs.GameOptions;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using System;
using InnerNet;
using UnityEngine;

namespace AmongUsRevamped;

[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.CoStartGame))]
internal class CoStartGamePatch
{
    public static Dictionary<PlayerControl, RoleTypes> AssignedRole = new();
    public static int shapeshifter;
    public static int phantom;
    public static int viper;
    public static int impostor;

    public static int scientist;
    public static int engineer;
    public static int noisemaker;
    public static int tracker;
    public static int detective;
    public static int judge;

    public static void Postfix(AmongUsClient __instance)
    {
        if (!AmongUsClient.Instance.AmHost) return;

        Logger.Info(" -------- GAME STARTED --------", "StartGame");
        Logger.Info($" Gamemode: {Options.Gamemode.GetString()}", "StartGame");
        Logger.Info($" Players: {PlayerControl.AllPlayerControls.Count}", "StartGame");
        Logger.Info($" Map: {(MapNames)GameOptionsManager.Instance.CurrentGameOptions.MapId}", "StartGame");

        if (Main.GM.Value)
        {
            Logger.Info($" Game Master Enabled", "StartGame");      
        }

        NormalGameEndChecker.imps.Clear();
        NormalGameEndChecker.LastWinReason = "";

        // Hereonwards is custom role assigning.
        if (!Main.GM.Value || Utils.isHideNSeek) return;

        impostor = Main.NormalOptions.NumImpostors;

        var impostorLimits = new SortedDictionary<int, int>
        {
            { 5, 1 },
            { 8, 2 },
            { int.MaxValue, 3 }
        };

        foreach (var limit in impostorLimits)
        {
            if (PlayerControl.AllPlayerControls.Count <= limit.Key)
            {
                impostor = Math.Min(impostor, limit.Value);
                break;
            }
        }
        var options = GameOptionsManager.Instance.CurrentGameOptions.RoleOptions;

        shapeshifter = options.GetNumPerGame(RoleTypes.Shapeshifter);
        phantom = options.GetNumPerGame(RoleTypes.Phantom);
        viper = options.GetNumPerGame(RoleTypes.Viper);

        scientist = options.GetNumPerGame(RoleTypes.Scientist);
        engineer = options.GetNumPerGame(RoleTypes.Engineer);
        noisemaker = options.GetNumPerGame(RoleTypes.Noisemaker);
        tracker = options.GetNumPerGame(RoleTypes.Tracker);
        detective = options.GetNumPerGame(RoleTypes.Detective);
        judge = options.GetNumPerGame(RoleTypes.Judge);

        var players = new System.Collections.Generic.List<PlayerControl>();

        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p != null && p.Data != null && p != PlayerControl.LocalPlayer) players.Add(p);
        }

        AssignedRole.Clear();

        for (int i = players.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            var temp = players[i];
            players[i] = players[j];
            players[j] = temp;
        }

        int assignedImpostors = 0;

        assignedImpostors += AssignRole(players, RoleTypes.Shapeshifter, Math.Min(shapeshifter, impostor));
        assignedImpostors += AssignRole(players, RoleTypes.Phantom, Math.Min(phantom, Math.Max(0, impostor - assignedImpostors)));
        assignedImpostors += AssignRole(players, RoleTypes.Viper, Math.Min(viper, Math.Max(0, impostor - assignedImpostors)));

        int remainingImpostors = Math.Max(0, impostor - assignedImpostors);

        AssignRole(players, RoleTypes.Impostor, remainingImpostors);
        AssignRole(players, RoleTypes.Engineer, engineer);
        AssignRole(players, RoleTypes.Scientist, scientist);
        AssignRole(players, RoleTypes.Noisemaker, noisemaker);
        AssignRole(players, RoleTypes.Tracker, tracker);
        AssignRole(players, RoleTypes.Detective, detective);
        AssignRole(players, RoleTypes.Judge, judge);
        AssignRole(players, RoleTypes.Crewmate, players.Count);
        AssignedRole[PlayerControl.LocalPlayer] = RoleTypes.Crewmate;
    }

    private static int AssignRole(System.Collections.Generic.List<PlayerControl> players, RoleTypes role, int amount)
    {
        int assigned = 0;

        while (assigned < amount && players.Count > 0)
        {
            var player = players[0];
            players.RemoveAt(0);
            AssignedRole[player] = role;
            assigned++;
        }
        return assigned;
    }
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSetRole))]
class PlayerControlSetRolePatch
{
    public static bool FirstAssign;
    public static readonly HashSet<byte> ProcessedPlayers = new();
    public static HashSet<byte> Seekers = new();
    public static HashSet<byte> manualSeekers = new();
    private static readonly System.Random rand = new System.Random();

    public static bool Prefix(PlayerControl __instance, ref RoleTypes roleType, ref bool canOverrideRole)
    {
        if (!FirstAssign || !AmongUsClient.Instance.AmHost) return true;

        if (!ProcessedPlayers.Add(__instance.PlayerId)) return true;

        RoleTypes assignedRole;

        if (CoStartGamePatch.AssignedRole.TryGetValue(__instance, out assignedRole))
        {
            roleType = assignedRole;
        }

        if (Utils.isHideNSeek && Seekers.Count() == 0 && Options.NumSeekers.GetInt() > 0)
        {
            int seekersCount = Options.NumSeekers.GetInt();

            if (manualSeekers.Count > seekersCount) seekersCount = manualSeekers.Count;

            var candidates = new List<PlayerControl>();
            foreach (var p in PlayerControl.AllPlayerControls)
            {
                if (!Main.GM.Value || p != PlayerControl.LocalPlayer) candidates.Add(p);
            }

            if (manualSeekers.Count == 0)
            {
                seekersCount = Math.Min(seekersCount, candidates.Count);
            }
            else
            {
                seekersCount = Math.Min(seekersCount, candidates.Count + manualSeekers.Count);                
            }

            foreach (byte id in manualSeekers)
            {
                if (Seekers.Count >= seekersCount) break;
                Seekers.Add(id);
            }

            candidates.RemoveAll(p => manualSeekers.Contains(p.PlayerId));

            for (int j = candidates.Count - 1; j > 0; j--)
            {
                int k = rand.Next(j + 1);
                (candidates[j], candidates[k]) = (candidates[k], candidates[j]);
            }

            foreach (var p in candidates)
            {
                if (Seekers.Count >= seekersCount) break;
                
                Seekers.Add(p.PlayerId);
            }
        }

        if (Utils.isHideNSeek && Options.NumSeekers.GetInt() > 0)
        {
            if (Seekers.Contains(__instance.PlayerId)) roleType = RoleTypes.Impostor;
            else roleType = RoleTypes.Engineer;
        }

        if (Options.Gamemode.GetValue() == 2 && !Utils.isHideNSeek)
        {
            if (Options.EngineerMode.GetBool()) roleType = RoleTypes.Engineer;
            else roleType = RoleTypes.Crewmate;
        }

        if (ProcessedPlayers.Count >= PlayerControl.AllPlayerControls.Count)
        {
            Seekers.Clear();
            FirstAssign = false;
            Logger.Info(" PCSRP successful", "RoleManaging");
        }
    
        return true;
    }
}

[HarmonyPatch(typeof(HudManager), nameof(HudManager.OnGameStart))]
internal static class OnGameStartPatch
{
    public static bool PastStartScreen;
    public static void Postfix()
    {
        if (AmongUsClient.Instance.AmHost && Options.Gamemode.GetValue() == 1 && Options.SNSChatInGame.GetBool() && !Utils.isHideNSeek)
        {
            PlayerControl.LocalPlayer.CmdReportDeadBody(null);
            if (MeetingHud.Instance != null) MeetingHud.Instance.RpcClose();
        }

        if (AmongUsClient.Instance.AmHost && Options.Gamemode.GetValue() == 3 && Options.PNSChatInGame.GetBool() && !Utils.isHideNSeek)
        {
            PlayerControl.LocalPlayer.CmdReportDeadBody(null);
            if (MeetingHud.Instance != null) MeetingHud.Instance.RpcClose();
        }

        foreach (var p in PlayerControl.AllPlayerControls)
        {
            Utils.StoredRoleText[p.PlayerId] = Utils.GetRoleText(p);
        }

        PastStartScreen = true;

        if (AmongUsClient.Instance.AmHost && Main.GM.Value)
        {
            if ((Options.SNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 1) || (Options.PNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 3)) return;
            
            Logger.Info($" Game Master Successful", "StartGame");
            PlayerControl.LocalPlayer.Exiled();
            PlayerControl.LocalPlayer.RpcSetRole(RoleTypes.CrewmateGhost);
        }
    }

    // All Patches below are for the speeded up Chat In Game.
    // We force the complete intro to skip using 2 patches.
    // Some PlayerData related things return null when you do this, so we have to set those all as well.
    [HarmonyPatch(typeof(ShhhBehaviour), nameof(ShhhBehaviour.PlayAnimation))]
    public static class ShhhBehaviourPlayAnimationPatch
	{
		static bool Prefix()
		{
            if (!AmongUsClient.Instance.AmHost) return true;

            if ((Options.SNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 1) || (Options.PNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 3))
            {
			    HudManager.Instance.shhhEmblem.gameObject.SetActive(false);
			    return false;
            }
            else return true;
        }
    }

    [HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.CoBegin))]
    public static class IntroCutsceneCoBeginPatch
    {
        public static void Postfix(IntroCutscene __instance, ref Il2CppSystem.Collections.IEnumerator __result)
        {
            if (!AmongUsClient.Instance.AmHost) return;
            
            if ((Options.SNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 1) || (Options.PNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 3))
            {
                __result = SkipIntro(__instance, __result).WrapToIl2Cpp();
            }
        }

        private static System.Collections.IEnumerator SkipIntro(IntroCutscene i, Il2CppSystem.Collections.IEnumerator k)
        {
            int steps = 0;

            while (k.MoveNext() && steps++ < 1024) {}

            if (steps >= 1024)
            {
                if (i != null && i.gameObject != null) i.gameObject.SetActive(false);
            }
            yield break;
        }
    }

    private static NamePlateViewData meetingNameplate;
    [HarmonyPatch(typeof(CosmeticsCache), nameof(CosmeticsCache.GetNameplate))]
    public static class CosmeticsCacheGetNameplatePatch
    {
        public static bool Prefix(ref NamePlateViewData __result)
        {
            if (!AmongUsClient.Instance.AmHost) return true;

            if ((Options.SNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 1) || (Options.PNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 3))
            {
                if (MeetingHud.Instance == null) return true;

                if (meetingNameplate == null)
                {
                    meetingNameplate = ScriptableObject.CreateInstance<NamePlateViewData>();
                    meetingNameplate.Image = null;
                }

                __result = meetingNameplate;
                return false;
            }
            else return true;
        }
    }

    [HarmonyPatch(typeof(CosmeticsCache), nameof(CosmeticsCache.Destroy))]
    public static class CosmeticsCacheDestroyPatch
    {
        public static void Postfix()
        {
            if (!AmongUsClient.Instance.AmHost) return;

            if ((Options.SNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 1) || (Options.PNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 3))
            {
                if (meetingNameplate != null) Object.Destroy(meetingNameplate);
                meetingNameplate = null;
            }
        }
    }

    [HarmonyPatch(typeof(ShapeshifterPanel), nameof(ShapeshifterPanel.SetPlayer))]
    public static class ShapeshifterPanelSetPlayerPatch
    {
        public static bool Prefix(ShapeshifterPanel __instance, int index, NetworkedPlayerInfo playerInfo, Il2CppSystem.Action onShift)
        {
            if (__instance == null || playerInfo == null || !AmongUsClient.Instance.AmHost) return true;

           if ((Options.SNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 1) || (Options.PNSChatInGameFast.GetBool() && Options.Gamemode.GetValue() == 3))
           {
                __instance.shapeshift = onShift;
                __instance.PlayerIcon.SetFlipX(false);
                __instance.PlayerIcon.ToggleName(false);

                SpriteRenderer[] componentsInChildren = __instance.GetComponentsInChildren<SpriteRenderer>();
                foreach (var spriteRenderer in componentsInChildren)
                {
                    spriteRenderer.material.SetInt(PlayerMaterial.MaskLayer, index + 2);
                }

                __instance.PlayerIcon.SetMaskLayer(index + 2);
                __instance.PlayerIcon.UpdateFromEitherPlayerDataOrCache(playerInfo, PlayerOutfitType.Default, PlayerMaterial.MaskType.ComplexUI, false, null);

                __instance.NameText.text = playerInfo.PlayerName;
                __instance.LevelNumberText.text = ProgressionManager.FormatVisualLevel(playerInfo.PlayerLevel);

                return false;
            }
            else return true;
        }
    }
}