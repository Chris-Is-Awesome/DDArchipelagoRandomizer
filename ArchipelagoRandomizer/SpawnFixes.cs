using HarmonyLib;

namespace DDoor.ArchipelagoRandomizer;

/// <summary>
/// Save files that would load the player into a spawn point that no longer spawns anyone
/// </summary>
[HarmonyPatch]
internal static class SpawnFixes
{
	private const string GraveyardScene = "lvl_Graveyard";
	// In front of Death's Door (after the Grey Crow fight, and on the way through the door). The player appears there
	// through a cutscene; once it's skipped or done, nothing spawns the player there.
	private const string AfterGreyCrowSpawn = "tdoor_gy";
	// The Lost Cemetery's door from the Hall of Doors
	private const string GraveyardDoorSpawn = "sdoor_graveyard";

	// After the save is read and before the game picks the scene and spawn point to load
	[HarmonyPostfix, HarmonyPatch(typeof(SaveSlot), nameof(SaveSlot.useSaveFile))]
	private static void FixSpawnPoint()
	{
		try
		{
			if (!Archipelago.Instance.IsConnected())
			{
				return;
			}
			GameSave save = GameSave.GetSaveData();
			if (save == null)
			{
				return;
			}
			// 0.5.6/0.5.7: the skipped Lord of Doors eulogy could end before it set the Lord of Doors as dead, which
			// left the Hall of Doors as before the fight (no Rusty Belltower Key)
			if (GoalModifications.IsReached(GoalModifications.Ending.LordOfDoors) && !save.IsKeyUnlocked(CutsceneSkips.LordOfDoorsDeadKey))
			{
				Logger.Log("The Lord of Doors was beaten but the save doesn't know it: setting c_loddead");
				save.SetKeyState(CutsceneSkips.LordOfDoorsDeadKey, true, true);
			}
			// Lord of Doors beaten, his ending skipped (it doesn't finish the goal) but the credits not marked yet: the
			// Lost Cemetery would hold its door shut for them
			if (save.IsKeyUnlocked(CutsceneSkips.LordOfDoorsDeadKey) && !save.IsKeyUnlocked(CutsceneSkips.CreditsDoneKey)
				&& CutsceneSkips.SkipsLordOfDoorsEnding())
			{
				CutsceneSkips.MarkCreditsWatched(save);
			}
			if (save.spawnScene != GraveyardScene || save.spawnId != AfterGreyCrowSpawn)
			{
				return;
			}
			// Always: saves from players who never got Death's cutscene there (Skip Cutscenes off, older mod versions)
			// got stuck the same way
			Logger.Log($"Save spawns at {AfterGreyCrowSpawn} in front of Death's Door, which can leave nobody spawned: moving it to the Lost Cemetery door");
			save.SetSpawnPoint(GraveyardScene, GraveyardDoorSpawn);
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Could not check the save's spawn point: {e}");
		}
	}

	// ItemChanger blocks the game's spawn override points (so door checks keep working), letting only a couple through.
	// The Lord of Doors' final fight needs one more: after the escape through the collapsing Hall of Doors, the
	// game moves the respawn to the middle of the hall (one staircase from the vault). Blocked, a death in the
	// fight put players back somewhere in the hall outside the way to the vault.
	private static readonly string[] AllowedOverrides = ["hod_boss_temp"];

	[HarmonyPostfix, HarmonyPatch(typeof(DoorOverrider), nameof(DoorOverrider.activate))]
	private static void AllowLordOfDoorsRespawn(DoorOverrider __instance)
	{
		try
		{
			if (!Archipelago.Instance.IsConnected() || System.Array.IndexOf(AllowedOverrides, __instance.keyId) < 0)
			{
				return;
			}
			GameSave save = GameSave.GetSaveData();
			string scene = GameSceneManager.GetCurrentSceneName();
			if (save.spawnScene == scene && save.spawnId == __instance.keyId)
			{
				return;
			}
			Logger.Log($"Respawn point set to {scene}/{__instance.keyId} (the game's own, which ItemChanger holds back)");
			save.SetSpawnPoint(scene, __instance.keyId);
			GameSave.SaveGameState();
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Could not set the Lord of Doors respawn point: {e}");
		}
	}

	// Kept in the log for reports of odd respawns and of voiding out over and over
	[HarmonyPrefix, HarmonyPatch(typeof(GameSceneManager), nameof(GameSceneManager.Respawn))]
	private static void LogRespawn()
	{
		GameSave save = GameSave.GetSaveData();
		Logger.Log($"Respawning in {GameSceneManager.GetCurrentSceneName()}: save spawn {save?.spawnScene}/{save?.spawnId}");
	}

	[HarmonyPrefix, HarmonyPatch(typeof(PlayerGlobal), nameof(PlayerGlobal.ResetToSafePosition))]
	private static void LogVoidOut(PlayerGlobal __instance)
	{
		Logger.Log($"Back to safe ground in {GameSceneManager.GetCurrentSceneName()}: from {__instance.transform.position} to {__instance.GetSafePos()}");
	}
}
