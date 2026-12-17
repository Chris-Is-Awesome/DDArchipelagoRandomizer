using UnityEngine;

namespace DDoor.ArchipelagoRandomizer;

#nullable enable
/// <summary>
/// Sometimes the game leaves the player's input paused (by a cutscene, a conversation or an item pickup that never
/// finishes), which also blocks the pause menu, so the only way out was closing the game.
/// - F8, or holding both sticks (L3 + R3) for two seconds, gives control back.
/// - When input stays paused for a long time with no cutscene playing, the state is written to the log once, so the
///   cause can be found.
/// </summary>
internal static class InputRescue
{
	private const float HoldTime = 2f;
	private const float StuckLogAfter = 20f;

	private static float sticksHeldSince = -1;
	private static float pausedSince = -1;
	private static bool loggedThisPause;

	internal static void Init()
	{
		Plugin.Instance.OnUpdate += Update;
	}

	private static void Update()
	{
		try
		{
			PlayerGlobal player = PlayerGlobal.instance;
			if (player == null || Archipelago.Instance == null || !Archipelago.Instance.IsConnected())
			{
				if (Input.GetKeyDown(KeyCode.F8))
				{
					Logger.Log($"Input rescue: F8 pressed but nothing to rescue (player {(player != null ? "present" : "missing")}, connected {Archipelago.Instance?.IsConnected() ?? false})");
				}
				return;
			}
			WatchForStuckInput(player);
			if (RescueRequested())
			{
				Rescue(player);
			}
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Input rescue failed: {e}");
			Plugin.Instance.OnUpdate -= Update;
		}
	}

	private static bool RescueRequested()
	{
		if (Input.GetKeyDown(KeyCode.F8))
		{
			return true;
		}
		InControl.InputDevice device = InControl.InputManager.ActiveDevice;
		bool held = device != null && device.LeftStickButton.IsPressed && device.RightStickButton.IsPressed;
		if (!held)
		{
			sticksHeldSince = -1;
			return false;
		}
		if (sticksHeldSince < 0)
		{
			sticksHeldSince = Time.unscaledTime;
			return false;
		}
		if (Time.unscaledTime - sticksHeldSince >= HoldTime)
		{
			// Once per hold
			sticksHeldSince = float.MaxValue;
			return true;
		}
		return false;
	}

	private static string State(PlayerGlobal player)
	{
		bool loading = GameSceneManager.instance != null && GameSceneManager.instance.IsLoading();
		return $"input paused {player.InputPaused()}, cutscene pause {player.IsInputPausedCutscene()}, talk pause {player.IsInputPausedTalk()}, "
			+ $"cutscene lock {Cutscene.cutsceneInputLocked}, cutscene {(Cutscene.locker != null ? Cutscene.locker.name : "-")}, loading {loading}, "
			+ $"scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}";
	}

	private static void WatchForStuckInput(PlayerGlobal player)
	{
		bool paused = player.InputPaused() || player.IsInputPausedCutscene() || player.IsInputPausedTalk();
		// The credits hold the controls on purpose
		if (!paused || Cutscene.locker != null || UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "_CREDITS")
		{
			pausedSince = -1;
			loggedThisPause = false;
			return;
		}
		if (pausedSince < 0)
		{
			pausedSince = Time.unscaledTime;
			return;
		}
		if (!loggedThisPause && Time.unscaledTime - pausedSince > StuckLogAfter)
		{
			loggedThisPause = true;
			Logger.LogWarning($"Input has been paused for {StuckLogAfter}s with no cutscene playing ({State(player)}). Press F8 or hold L3 + R3 to get control back.");
		}
	}

	private static void Rescue(PlayerGlobal player)
	{
		Logger.Log($"Input rescue requested: {State(player)}");
		Cutscene.cutsceneInputLocked = false;
		player.UnPauseInput_Talk();
		player.UnPauseInput_Cutscene();
		player.UnPauseInput();
		UIMenuPauseController pause = UIMenuPauseController.instance;
		if (pause != null)
		{
			pause.SetCanPause(true);
		}
		pausedSince = -1;
		loggedThisPause = false;
		UIManager.Instance.ShowNotification("Controls restored");
		Logger.Log($"Input rescue done: {State(player)}");
	}
}
