using DDoor.AddUIToOptionsMenu;
using DDoor.ArchipelagoRandomizer.UI;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using UnityEngine;

namespace DDoor.ArchipelagoRandomizer;

internal class UIManager
{
	public static readonly UIManager instance = new();
	public static UIManager Instance => instance;
	private static readonly ConnectionMenu connectionMenu = new();
	private static readonly NotificationPopup notificationHandler = new();

	private static string UpdateVersion = "";
	private static bool UpdateAvailable = false;

	// Notifications asked for from another thread (the connection's), shown on the main thread
	private static readonly ConcurrentQueue<string> pendingNotifications = new();
	private static int mainThreadId = -1;

	private UIManager() { }

	/// <summary>
	/// Called every frame from Plugin.Update on the main thread
	/// </summary>
	internal static void ShowPendingNotifications()
	{
		mainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
		while (pendingNotifications.TryDequeue(out string message))
		{
			notificationHandler.Show(message);
		}
	}

	public void ShowConnectionMenu()
	{
		connectionMenu.Show();
	}

	public void HideConnectionMenu()
	{
		connectionMenu.Hide();
	}

	public void ShowNotification(string message)
	{
		// Touching UI from another thread corrupts it and can crash the game
		if (System.Threading.Thread.CurrentThread.ManagedThreadId != mainThreadId)
		{
			pendingNotifications.Enqueue(message);
			return;
		}
		notificationHandler.Show(message);
	}

	internal void AddOptionsMenuItems()
	{
		AddDeathlinkToggle();
		AddTrapLinkToggle();
		AddItemHandlingToggle();
		AddCutsceneToggle();
		AddEnemyRandoToggle();
		AddEnemyRandoFixedToggle();
		AddBorderlessToggle();
		AddGoalHudToggle();
		IngameUIManager.RetriggerModifyingOptionsMenuTitleScreen();
	}

	private void AddDeathlinkToggle()
	{
		OptionsToggle optionsToggle = new(itemText: "DEATHLINK", gameObjectName: "ARCHIPELAGO_UI_ToggleDeathlink", id: "ToggleDeathlink", relevantScenes: [IngameUIManager.RelevantScene.TitleScreen], toggleAction: Archipelago.Instance.ToggleDeathlink, toggleValueInitializer: Archipelago.Instance.InitializeDeathlinkToggle, contextText: "BUTTON:CONFIRM Toggle Deathlink BUTTON:BACK Back");
		IngameUIManager.AddOptionsMenuItem(optionsToggle);
	}

	private void AddTrapLinkToggle()
	{
		OptionsToggle optionsToggle = new(itemText: "TRAPLINK", gameObjectName: "ARCHIPELAGO_UI_ToggleTrapLink", id: "ToggleTrapLink", relevantScenes: [IngameUIManager.RelevantScene.TitleScreen], toggleAction: Archipelago.Instance.ToggleTrapLink, toggleValueInitializer: Archipelago.Instance.InitializeTrapLinkToggle, contextText: "BUTTON:CONFIRM Toggle TrapLink BUTTON:BACK Back");
		IngameUIManager.AddOptionsMenuItem(optionsToggle);
	}

	private void AddItemHandlingToggle()
	{
		OptionsToggle optionsToggle = new(itemText: "FAST ITEMS", gameObjectName: "ARCHIPELAGO_UI_ToggleItemHandling", id: "ToggleItemHandling", relevantScenes: [IngameUIManager.RelevantScene.TitleScreen, IngameUIManager.RelevantScene.InGame], toggleAction: Archipelago.Instance.ToggleItemHandling, toggleValueInitializer: Archipelago.Instance.InitializeItemHandling, contextText: "BUTTON:CONFIRM Toggle Fast Items BUTTON:BACK Back");
		IngameUIManager.AddOptionsMenuItem(optionsToggle);
	}

	private void AddCutsceneToggle()
	{
		OptionsToggle optionsToggle = new(itemText: "SKIP CUTSCENES", gameObjectName: "ARCHIPELAGO_UI_ToggleSkipCutscenes", id: "ToggleSkipCutscenes", relevantScenes: [IngameUIManager.RelevantScene.TitleScreen], toggleAction: Archipelago.Instance.ToggleSkipCutscenes, toggleValueInitializer: Archipelago.Instance.InitializeSkipCutscenes, contextText: "BUTTON:CONFIRM Toggle Skip Cutscenes BUTTON:BACK Back");
		IngameUIManager.AddOptionsMenuItem(optionsToggle);
	}

	private void AddEnemyRandoToggle()
	{
		OptionsToggle optionsToggle = new(itemText: "ENEMY RANDOMIZER", gameObjectName: "ARCHIPELAGO_UI_ToggleEnnemyRando", id: "ToggleEnnemyRando", relevantScenes: [IngameUIManager.RelevantScene.TitleScreen], toggleAction: Archipelago.Instance.ToggleEnemyRando, toggleValueInitializer: Archipelago.Instance.InitializeEnemyRando, contextText: "BUTTON:CONFIRM Toggle Enemy Ranndomizer BUTTON:BACK Back");
		IngameUIManager.AddOptionsMenuItem(optionsToggle);
	}

	private void AddBorderlessToggle()
	{
		OptionsToggle optionsToggle = new(itemText: "BORDERLESS FULLSCREEN", gameObjectName: "ARCHIPELAGO_UI_ToggleStayVisible", id: "ToggleStayVisible", relevantScenes: [IngameUIManager.RelevantScene.TitleScreen, IngameUIManager.RelevantScene.InGame], toggleAction: Archipelago.Instance.ToggleStayVisibleUnfocused, toggleValueInitializer: Archipelago.Instance.InitializeStayVisibleUnfocused, contextText: "BUTTON:CONFIRM On: fullscreen without a border that stays on screen when you click another window (after a restart) BUTTON:BACK Back");
		IngameUIManager.AddOptionsMenuItem(optionsToggle);
	}

	private void AddGoalHudToggle()
	{
		OptionsToggle optionsToggle = new(itemText: "SHOW GOAL PROGRESS", gameObjectName: "ARCHIPELAGO_UI_ToggleGoalHud", id: "ToggleGoalHud", relevantScenes: [IngameUIManager.RelevantScene.TitleScreen, IngameUIManager.RelevantScene.InGame], toggleAction: Archipelago.Instance.ToggleGoalHud, toggleValueInitializer: Archipelago.Instance.InitializeGoalHud, contextText: "BUTTON:CONFIRM On: your goal progress is shown in the bottom right corner BUTTON:BACK Back");
		IngameUIManager.AddOptionsMenuItem(optionsToggle);
	}

	private void AddEnemyRandoFixedToggle()
	{
		OptionsToggle optionsToggle = new(itemText: "FIXED RANDOM ENEMIES", gameObjectName: "ARCHIPELAGO_UI_ToggleEnemyRandoFixed", id: "ToggleEnemyRandoFixed", relevantScenes: [IngameUIManager.RelevantScene.TitleScreen], toggleAction: Archipelago.Instance.ToggleEnemyRandoFixed, toggleValueInitializer: Archipelago.Instance.InitializeEnemyRandoFixed, contextText: "BUTTON:CONFIRM On: enemies stay the same in this save. Off: rerolled on every load BUTTON:BACK Back");
		IngameUIManager.AddOptionsMenuItem(optionsToggle);
	}

	internal void CheckPluginVersion()
	{
		UpdateVersion = MyPluginInfo.PLUGIN_VERSION;
		try
		{
			HttpWebRequest Request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/Chris-Is-Awesome/DDArchipelagoRandomizer/releases");
			Request.UserAgent = "request";
			HttpWebResponse response = (HttpWebResponse)Request.GetResponse();
			StreamReader Reader = new StreamReader(response.GetResponseStream());
			string JsonResponse = Reader.ReadToEnd();
			JArray Releases = JArray.Parse(JsonResponse);
			UpdateVersion = Releases[0]["tag_name"].ToString();
			UpdateAvailable = IsNewerVersion(UpdateVersion.Replace("v", ""));
		}
		catch (Exception e)
		{
			Logger.Log(e.Message);
		}
		if (UpdateAvailable)
		{
			PathUtil.GetByPath("TitleScreen", "UI_PauseCanvas").AddComponent<NotificationDisplay>();
			Logger.Log("Added notification to scene");
		}

		static bool IsNewerVersion(string newVersion)
		{
			Version currentVersion = new Version(MyPluginInfo.PLUGIN_VERSION);
			Version latestVersion = new Version(newVersion);

			return latestVersion.CompareTo(currentVersion) > 0;
		}
	}

	internal void DisplayUpdateNotification()
	{
		ShowNotification($"DDArchipelagoRandomizer update available: {UpdateVersion}");
	}

	private class NotificationDisplay : MonoBehaviour
	{
		private void Start()
		{
			Instance.DisplayUpdateNotification();
		}
	}
	
}