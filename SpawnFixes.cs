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
			if (save == null || save.spawnScene != GraveyardScene || save.spawnId != AfterGreyCrowSpawn)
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
}
