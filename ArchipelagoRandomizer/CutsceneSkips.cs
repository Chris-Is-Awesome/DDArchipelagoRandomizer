using DDoor.AddUIToOptionsMenu;
using HarmonyLib;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace DDoor.ArchipelagoRandomizer;

/// <summary>
/// Skip Cutscenes: skips the cutscenes that play after boss fights, and the Lord of Doors and True Ending
/// sequences when they don't finish your goal. The boss ones are cut straight to their end (InstantSkips); the
/// ending ones are fast-forwarded, so everything they do along the way still happens (story keys, scene loads).
/// </summary>
[HarmonyPatch]
internal static class CutsceneSkips
{
	private const double Speed = 30;

	private readonly struct CutsceneId
	{
		public readonly string Scene;
		public readonly string Name;
		public CutsceneId(string scene, string name)
		{
			Scene = scene;
			Name = name;
		}
		public bool Matches(Cutscene cutscene) =>
			string.Equals(cutscene.gameObject.scene.name, Scene, System.StringComparison.OrdinalIgnoreCase) && cutscene.name == Name;
	}

	// ---------------------------------------------------------------- cut to the end
	/// <summary>
	/// Cut straight to the end instead of fast-forwarding (that looked janky). Jumping to the end leaves out what
	/// the cutscene does along the way, so that is done first, the same calls the cutscene itself makes (read from
	/// its log): souls, items (the Giant Soul goes through ItemChanger's AddItem patch, so the check is sent), and
	/// the keys other objects unlock during it. The cutscene then ends as usual: its own key, the objects it switches
	/// on afterwards, the save. The boss's death pauses the player's input and the cutscene normally gives control
	/// back along the way, so that is done at the end too.
	/// </summary>
	private sealed class InstantSkip(CutsceneId id, int souls, string[] items, string[] keyObjects)
	{
		public readonly CutsceneId Id = id;
		public readonly int Souls = souls;
		public readonly string[] Items = items;
		/// <summary>Paths (in the cutscene's scene) of objects whose BaseKey the cutscene unlocks along the way</summary>
		public readonly string[] KeyObjects = keyObjects;
	}

	private static readonly InstantSkip[] InstantSkips =
	[
		// The crow taking the Demonic Forest Spirit's soul: 100 souls and the way out (tutdoor)
		new(new("lvl_Tutorial", "CUTSCENE_Steal"), 100, [], ["ACtivate"]),
		// (Not the Frog King: his arena only gets its way out when the scene loads with him dead, so his Grave
		// Digger scene plays in full)
		// The Grave Digger after the Urn Witch: 300 souls, the Giant Soul, the bridge out of the arena
		new(new("boss_Grandma", "GD_CUTSCENE"), 300, ["soul_gran"], ["R_GrandmaBoss (1)/_CONTENTS/_CUTSCENES/GD_CUTSCENE/RaiseBridge"]),
		// The Grave Digger after Betty: 700 souls, the Giant Soul, the bard's after-Betty key
		new(new("boss_betty", "GD_CUTSCENE"), 700, ["soul_yeti"], ["SceneMover/R_Betty/_CONTENTS/GD_CUTSCENE/GDstart"]),
	];

	// Cut cutscenes until they have ended
	private static readonly HashSet<Cutscene> cut = [];

	private static bool SkipCutscenesOn => Archipelago.Instance.IsConnected() && Archipelago.Instance.apConfig.SkipCutscenes;

	private static InstantSkip? FindInstantSkip(Cutscene cutscene)
	{
		if (!SkipCutscenesOn)
		{
			return null;
		}
		foreach (InstantSkip skip in InstantSkips)
		{
			if (skip.Id.Matches(cutscene))
			{
				return skip;
			}
		}
		return null;
	}

	private static void CutToEnd(Cutscene cutscene, InstantSkip skip)
	{
		// The game calls Trigger more than once for some cutscenes
		if (!cut.Add(cutscene))
		{
			return;
		}
		Logger.Log($"Skip Cutscenes: cutting {cutscene.gameObject.scene.name}/{cutscene.name} to its end");
		if (skip.Souls > 0)
		{
			cutscene.GainSouls(skip.Souls);
		}
		foreach (string item in skip.Items)
		{
			cutscene.AddItem(item);
		}
		foreach (string path in skip.KeyObjects)
		{
			BaseKey key = null;
			try
			{
				GameObject obj = PathUtil.GetByPath(cutscene.gameObject.scene.name, path);
				key = obj != null ? obj.GetComponent<BaseKey>() : null;
			}
			catch (System.Exception)
			{
				// Missing object: reported below
			}
			if (key == null)
			{
				Logger.LogError($"Skip Cutscenes: no key at {path} in {cutscene.gameObject.scene.name}");
				continue;
			}
			key.Unlock();
		}
		cutscene.skipCutscene();
		Plugin.StartRoutine(FinishCut(cutscene));
	}

	/// <summary>Dialogue that already started pauses the timeline: close it so the cutscene reaches its end</summary>
	private static IEnumerator FinishCut(Cutscene cutscene)
	{
		float until = Time.realtimeSinceStartup + 5f;
		while (cutscene != null && cutscene.playing && Time.realtimeSinceStartup < until)
		{
			if (!cutscene.timelinePlaying)
			{
				foreach (NPCCharacter npc in cutscene.GetComponentsInChildren<NPCCharacter>(true))
				{
					if (npc.activeForInput)
					{
						npc.endSpeech();
					}
				}
				cutscene.skipCutscene();
			}
			yield return null;
		}
		if (cutscene != null && cut.Remove(cutscene))
		{
			// Ended some other way (or not at all): still give control back
			GiveControlBack(cutscene);
		}
	}

	/// <summary>
	/// What the cut part of the cutscene would have done at its end: the boss's death paused the player's input
	/// (the Urn Witch's does, through PlayerGlobal.PauseInput) and the cutscene shows the player and gives
	/// control back with its own signals, which jumping to the end skips
	/// </summary>
	private static void GiveControlBack(Cutscene cutscene)
	{
		try
		{
			cutscene.ShowPlayer(true);
			cutscene.CameraTrackPlayer(true);
			if (PlayerGlobal.instance != null)
			{
				PlayerGlobal.instance.UnPauseInput_Cutscene();
			}
			Logger.Log($"Skip Cutscenes: gave control back after {cutscene.name}");
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Skip Cutscenes: could not give control back after {cutscene.name}: {e}");
		}
	}

	// ---------------------------------------------------------------- fast-forward
	// Only fast-forwarded when that ending doesn't complete the goal
	private static readonly CutsceneId[] LordOfDoorsCutscenes =
	[
		new("lvl_HallOfDoors_BOSSFIGHT", "CUTSCENE_LodDeath"),
		new("lvl_HallOfDoors_BOSSFIGHT", "CUTSCENE_LodEulogy"),
	];

	private static readonly CutsceneId[] TrueEndingCutscenes =
	[
		new("lvlConnect_Fortress_Mountaintops", "TRUTH"),
		new("TruthExpo", "TRUTH_Exposition"),
		new("TruthExpo", "End"),
		new("lvl_Graveyard", "TruthCrow_CUTSCENE"),
	];

	private static readonly HashSet<Cutscene> skipping = [];

	private static bool Any(CutsceneId[] ids, Cutscene cutscene)
	{
		foreach (CutsceneId id in ids)
		{
			if (id.Matches(cutscene))
			{
				return true;
			}
		}
		return false;
	}

	private static bool ShouldFastForward(Cutscene cutscene)
	{
		if (!SkipCutscenesOn)
		{
			return false;
		}
		GoalModifications goals = GoalModifications.Instance;
		if (Any(LordOfDoorsCutscenes, cutscene))
		{
			return goals == null || !goals.EndingFinishesGoal(GoalModifications.Ending.LordOfDoors);
		}
		if (Any(TrueEndingCutscenes, cutscene))
		{
			return goals == null || !goals.EndingFinishesGoal(GoalModifications.Ending.TrueEnding);
		}
		return false;
	}

	// Signals in the last moments of a timeline (the eulogy's scene load to the Lost Cemetery) can be jumped over at
	// full speed when the timeline ends, so the end plays at normal speed
	private const double NormalSpeedForLast = 2.5;

	private static void FastForward(Cutscene cutscene)
	{
		PlayableDirector director = cutscene.timeline;
		if (director == null || !director.playableGraph.IsValid() || director.playableGraph.GetRootPlayableCount() == 0)
		{
			return;
		}
		double speed = director.duration - director.time <= NormalSpeedForLast ? 1 : Speed;
		director.playableGraph.GetRootPlayable(0).SetSpeed(speed);
	}

	private static readonly HashSet<Cutscene> watched = [];

	/// <summary>Slows the timeline down for its end, and makes sure the Lord of Doors' eulogy leaves its scene</summary>
	private static IEnumerator WatchFastForward(Cutscene cutscene)
	{
		if (!watched.Add(cutscene))
		{
			yield break;
		}
		string scene = cutscene.gameObject.scene.name;
		bool eulogy = LordOfDoorsEulogy.Matches(cutscene);
		float stoppedSince = -1f;
		double lastTime = -1;
		float lastProgress = Time.realtimeSinceStartup;
		bool loggedStuck = false;
		while (cutscene != null && SceneManager.GetActiveScene().name == scene)
		{
			PlayableDirector director = cutscene.timeline;
			// Over: the timeline's graph is gone (it stopped at its end) or it holds on its last frame. Paused for
			// dialogue doesn't count.
			bool ended = director == null || !director.playableGraph.IsValid() || director.time >= director.duration - 0.05;
			// Or, for the eulogy, stuck halfway: no progress for 25 seconds (dialogue is pressed through well before)
			if (!ended && eulogy)
			{
				if (director.time != lastTime)
				{
					lastTime = director.time;
					lastProgress = Time.realtimeSinceStartup;
				}
				else if (Time.realtimeSinceStartup - lastProgress > 25f)
				{
					if (!loggedStuck)
					{
						Logger.Log($"After the Lord of Doors: the eulogy is stuck at {director.time:0.0}s of {director.duration:0.0}s");
						loggedStuck = true;
					}
					ended = true;
				}
			}
			if (!ended)
			{
				stoppedSince = -1f;
				if (skipping.Contains(cutscene) && director.duration - director.time <= NormalSpeedForLast)
				{
					FastForward(cutscene);
				}
			}
			else if (!eulogy)
			{
				break;
			}
			else if (stoppedSince < 0f)
			{
				stoppedSince = Time.realtimeSinceStartup;
			}
			else if (Time.realtimeSinceStartup - stoppedSince > 4f)
			{
				if (!leftEulogy)
				{
					// The eulogy is over but nothing took the player to the Lost Cemetery
					Logger.Log("After the Lord of Doors: the eulogy ended without leaving, going to the Lost Cemetery door");
					LeaveEulogy(cutscene);
				}
				break;
			}
			yield return null;
		}
		watched.Remove(cutscene);
	}

	private static bool leftEulogy;
	internal const string LordOfDoorsDeadKey = "c_loddead";

	private static bool eulogyCutPending;

	private static IEnumerator LeaveEulogyNextFrame(Cutscene cutscene)
	{
		yield return null;
		eulogyCutPending = false;
		if (!leftEulogy)
		{
			LeaveEulogy(cutscene);
		}
	}

	/// <summary>
	/// Skipping the Lord of Doors' ending without him finishing the goal: the crows' cutscene and the credits in the
	/// Lost Cemetery count as watched. Set before the cemetery loads, or its door to the Hall of Doors stays shut
	/// for the cutscene that won't play.
	/// </summary>
	internal static void MarkCreditsWatched(GameSave save)
	{
		if (save != null && !save.IsKeyUnlocked(CreditsDoneKey))
		{
			Logger.Log("Skip Cutscenes: the crows' cutscene and the credits after the Lord of Doors count as watched");
			save.SetKeyState(CreditsDoneKey, true, true);
		}
	}

	internal const string CreditsDoneKey = "credits_done";

	internal static bool SkipsLordOfDoorsEnding()
	{
		GoalModifications goals = GoalModifications.Instance;
		return SkipCutscenesOn && (goals == null || !goals.EndingFinishesGoal(GoalModifications.Ending.LordOfDoors));
	}

	private static void LeaveEulogy(Cutscene cutscene)
	{
		try
		{
			leftEulogy = true;
			skipping.Remove(cutscene);
			if (Cutscene.locker == cutscene)
			{
				Cutscene.locker = null;
			}
			// The cutscene locked prompts (doors, talking, pickups); it isn't the locker any more, so its own
			// clean-up won't unlock them
			Cutscene.cutsceneInputLocked = false;
			Time.timeScale = 1f;
			GameSave save = GameSave.GetSaveData();
			// What the rest of the eulogy would have set: the Hall of Doors after the Lord of Doors (with the Rusty
			// Belltower Key) goes by it
			save.SetKeyState(LordOfDoorsDeadKey, true, true);
			if (SkipsLordOfDoorsEnding())
			{
				MarkCreditsWatched(save);
			}
			DoorTrigger.currentTargetDoor = GraveyardDoor;
			LevelSpawn.currentSpawnID = GraveyardDoor;
			save.SetSpawnPoint(GraveyardScene, GraveyardDoor);
			GameSceneManager.LoadScene(GraveyardScene, true);
			UI_Control.ShowUI();
			if (PlayerGlobal.instance != null)
			{
				PlayerGlobal.instance.ShowMesh(true);
				PlayerGlobal.instance.UnPauseInput_Cutscene();
			}
			if (UIMenuPauseController.instance)
			{
				UIMenuPauseController.instance.SetCanPause(true);
			}
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Could not leave the Lord of Doors' eulogy: {e}");
		}
	}

	[HarmonyPostfix, HarmonyPatch(typeof(Cutscene), nameof(Cutscene.Trigger))]
	private static void SkipOnTrigger(Cutscene __instance)
	{
		try
		{
			if (!__instance.playing)
			{
				return;
			}
			InstantSkip? instant = FindInstantSkip(__instance);
			if (instant != null)
			{
				CutToEnd(__instance, instant);
				return;
			}
			if (!ShouldFastForward(__instance))
			{
				return;
			}
			if (TrueEndingStart.Matches(__instance))
			{
				Logger.Log("Skip Cutscenes: cutting the True Ending, back to the Camp of the Free Crows door");
				leftTrueEnding = false;
				Plugin.StartRoutine(CutTrueEnding(__instance));
				return;
			}
			if (Any(LordOfDoorsCutscenes, __instance))
			{
				// His death and the eulogy (the Grave Digger's speech) are cut, like the True Ending (the eulogy also
				// gets stuck when sped up): straight to the Lost Cemetery door, with what they and the credits would
				// have set. His death cutscene triggers twice; one cut is enough.
				if (!eulogyCutPending)
				{
					eulogyCutPending = true;
					leftEulogy = false;
					Logger.Log($"Skip Cutscenes: cutting the Lord of Doors' ending ({__instance.name}), going to the Lost Cemetery door");
					Plugin.StartRoutine(LeaveEulogyNextFrame(__instance));
				}
				return;
			}
			skipping.Add(__instance);
			FastForward(__instance);
			if (LordOfDoorsEulogy.Matches(__instance))
			{
				leftEulogy = false;
			}
			Plugin.StartRoutine(WatchFastForward(__instance));
			Logger.Log($"Skip Cutscenes: fast-forwarding {__instance.gameObject.scene.name}/{__instance.name}");
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Could not skip cutscene {__instance.name}: {e}");
		}
	}

	// Dialogue pauses the timeline; it starts again at normal speed
	[HarmonyPostfix, HarmonyPatch(typeof(Cutscene), nameof(Cutscene.ResumeTimeline))]
	private static void KeepFastForwarding(Cutscene __instance)
	{
		if (skipping.Contains(__instance))
		{
			FastForward(__instance);
		}
	}

	[HarmonyPostfix, HarmonyPatch(typeof(Cutscene), nameof(Cutscene.EndCutscene))]
	private static void Done(Cutscene __instance)
	{
		skipping.Remove(__instance);
		if (cut.Remove(__instance))
		{
			GiveControlBack(__instance);
		}
	}

	// The dialogue inside a skipped cutscene: closed straight away in a cut one, pressed through as if the button
	// were pressed every frame in a fast-forwarded one
	[HarmonyPostfix, HarmonyPatch(typeof(NPCCharacter), nameof(NPCCharacter.Trigger))]
	private static void SkipDialogue(NPCCharacter __instance)
	{
		// The dialogue's own cutscene, or the one playing (the eulogy's speech belongs to another cutscene object)
		Cutscene cutscene = __instance.cutscene;
		if (cutscene == null || (!cut.Contains(cutscene) && !skipping.Contains(cutscene)))
		{
			cutscene = Cutscene.locker;
		}
		if (cutscene == null)
		{
			Logger.Log($"Skip Cutscenes: dialogue {__instance.name} outside a cutscene");
			return;
		}
		if (skipping.Contains(cutscene))
		{
			Logger.Log($"Skip Cutscenes: pressing through dialogue {__instance.name} in {cutscene.name}");
		}
		if (cut.Contains(cutscene))
		{
			__instance.endSpeech();
			return;
		}
		if (skipping.Contains(cutscene))
		{
			Plugin.StartRoutine(PressThrough(__instance, cutscene));
		}
	}

	private static IEnumerator PressThrough(NPCCharacter npc, Cutscene cutscene)
	{
		// Give up after a while rather than pressing forever if something unexpected happens
		float until = Time.realtimeSinceStartup + 20f;
		while (npc != null && Time.realtimeSinceStartup < until && skipping.Contains(cutscene))
		{
			if (npc.activeForInput)
			{
				try
				{
					npc.progressInteraction();
				}
				catch (System.Exception e)
				{
					Logger.LogError($"Could not skip dialogue in {cutscene.name}: {e}");
					yield break;
				}
			}
			else if (cutscene.timelinePlaying)
			{
				// Dialogue closed and the cutscene goes on
				yield break;
			}
			yield return null;
		}
	}

	// ---------------------------------------------------------------- after the Lord of Doors
	private static readonly CutsceneId LordOfDoorsEulogy = new("lvl_HallOfDoors_BOSSFIGHT", "CUTSCENE_LodEulogy");
	private const string GraveyardScene = "lvl_Graveyard";
	private const string GraveyardDoor = "sdoor_graveyard";

	/// <summary>
	/// The Lord of Doors' eulogy ends by loading the Lost Cemetery, where the crows' cutscene with the credits
	/// places the player. That cutscene doesn't play when the True Ending was done first (the cemetery is then in
	/// its after-True-Ending state), which left the player falling in the void; and when the Lord of Doors doesn't
	/// finish the goal, Skip Cutscenes skips it. In both cases arrive at the Lost Cemetery door instead.
	/// </summary>
	private static void RedirectAfterEulogy(Cutscene cutscene, string nextScene)
	{
		try
		{
			if (!Archipelago.Instance.IsConnected() || !LordOfDoorsEulogy.Matches(cutscene)
				|| !string.Equals(nextScene, GraveyardScene, System.StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			leftEulogy = true;
			GameSave save = GameSave.GetSaveData();
			bool trueEndingDone = save.IsKeyUnlocked("truth_expo") || save.IsKeyUnlocked("truth_done");
			GoalModifications goals = GoalModifications.Instance;
			bool skipCredits = Archipelago.Instance.apConfig.SkipCutscenes
				&& (goals == null || !goals.EndingFinishesGoal(GoalModifications.Ending.LordOfDoors));
			if (!trueEndingDone && !skipCredits)
			{
				return;
			}
			Logger.Log($"After the Lord of Doors: arriving at the Lost Cemetery door ({(trueEndingDone ? "True Ending already done" : "not the final goal")})");
			if (skipCredits)
			{
				MarkCreditsWatched(save);
			}
			DoorTrigger.currentTargetDoor = GraveyardDoor;
			LevelSpawn.currentSpawnID = GraveyardDoor;
			save.SetSpawnPoint(GraveyardScene, GraveyardDoor);
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Could not redirect after the Lord of Doors: {e}");
		}
	}

	// ---------------------------------------------------------------- after the True Ending
	/// <summary>
	/// The True Ending ends by going back to the title screen. When it doesn't finish the goal, go on playing
	/// instead: arrive back in the Camp of the Free Crows, at its door (Olaf).
	/// </summary>
	private const string CampScene = "lvlConnect_Fortress_Mountaintops";
	// The Camp's door to the Hall of Doors
	private const string CampDoor = "sdoor_covenant";

	[HarmonyPrefix, HarmonyPatch(typeof(Cutscene), nameof(Cutscene.ReturnToTitle))]
	private static bool StayInGameAfterTrueEnding(Cutscene __instance)
	{
		try
		{
			if (!Archipelago.Instance.IsConnected())
			{
				return true;
			}
			string scene = __instance.gameObject.scene.name;
			bool trueEnding = Any(TrueEndingCutscenes, __instance) || scene == "TruthExpo";
			GoalModifications goals = GoalModifications.Instance;
			if (!trueEnding || (goals != null && goals.EndingFinishesGoal(GoalModifications.Ending.TrueEnding)))
			{
				return true;
			}
			Logger.Log($"True Ending ({scene}/{__instance.name}) doesn't finish the goal: going back to the Camp of the Free Crows instead of the title screen");
			GoBackToCamp(__instance);
			return false;
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Could not stay in the game after the True Ending: {e}");
			return true;
		}
	}

	// What the True Ending's cutscenes set along the way (the exposition, its achievement, and the crow in the Lost
	// Cemetery afterwards)
	private static readonly string[] TrueEndingKeys = ["truth_expo", "ach_truth", "truth_done"];
	private static readonly CutsceneId TrueEndingStart = new("lvlConnect_Fortress_Mountaintops", "TRUTH");
	private static bool leftTrueEnding;

	/// <summary>
	/// The True Ending sped up is a lot of flashing, so when it doesn't finish the goal it is cut: its story keys are
	/// set and the Camp of the Free Crows loads again, at its door
	/// </summary>
	private static IEnumerator CutTrueEnding(Cutscene cutscene)
	{
		yield return null;
		if (leftTrueEnding)
		{
			yield break;
		}
		leftTrueEnding = true;
		try
		{
			GameSave save = GameSave.GetSaveData();
			foreach (string key in TrueEndingKeys)
			{
				save.SetKeyState(key, true, true);
			}
			// Both endings count and the Lord of Doors is still to come: his ending keeps these keys back until then
			GoalModifications.HoldTruthKeys();
			GoBackToCamp(cutscene);
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Could not cut the True Ending: {e}");
		}
	}

	private static void GoBackToCamp(Cutscene __instance)
	{
		{
			skipping.Remove(__instance);
			if (Cutscene.locker == __instance)
			{
				Cutscene.locker = null;
			}
			// The cutscene locked prompts (doors, talking, pickups); it isn't the locker any more, so its own
			// clean-up won't unlock them
			Cutscene.cutsceneInputLocked = false;
			Time.timeScale = 1f;
			GameSave save = GameSave.GetSaveData();
			DoorTrigger.currentTargetDoor = CampDoor;
			LevelSpawn.currentSpawnID = CampDoor;
			save.SetSpawnPoint(CampScene, CampDoor);
			GameSceneManager.LoadScene(CampScene, true);
			if (ScreenFade.instance)
			{
				ScreenFade.instance.SetColor(Color.black, false);
			}
			GameSceneManager.SetFadeInTime(2f);
			UI_Control.ShowUI();
			if (PlayerGlobal.instance != null)
			{
				PlayerGlobal.instance.ShowMesh(true);
				PlayerGlobal.instance.UnPauseInput_Cutscene();
			}
			if (UIMenuPauseController.instance)
			{
				UIMenuPauseController.instance.SetCanPause(true);
			}
		}
	}

	[HarmonyPrefix, HarmonyPatch(typeof(Cutscene), nameof(Cutscene.LoadScene))]
	private static void BeforeLoadScene(Cutscene __instance, string nextScene) => RedirectAfterEulogy(__instance, nextScene);

	[HarmonyPrefix, HarmonyPatch(typeof(Cutscene), nameof(Cutscene.LoadSceneNoSoundFade))]
	private static void BeforeLoadSceneNoFade(Cutscene __instance, string nextScene) => RedirectAfterEulogy(__instance, nextScene);
}
