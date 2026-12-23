using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using System.Runtime.CompilerServices;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using AGM = DDoor.AlternativeGameModes;

namespace DDoor.ArchipelagoRandomizer;

[BepInPlugin("deathsdoor.archipelagorandomizer", MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
[BepInDependency("deathsdoor.itemchanger")]
[BepInDependency("deathsdoor.alternativegamemodes")]
[BepInDependency("deathsdoor.magicui")]
[BepInDependency("deathsdoor.adduitooptionsmenu")]
[BepInDependency("deathsdoor.returntospawn", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BaseUnityPlugin
{
	internal static new ManualLogSource Logger;
	private static Plugin instance;
	private Harmony harmony;

	public static Plugin Instance => instance;
	public int InitStatus { get; internal set; } = 0;

#nullable enable
	internal event UnityAction? OnUpdate;

	private void Awake()
	{
		instance = this;

		// Only show Unity logs that are errors
		Application.logMessageReceivedThreaded += (condition, stackTrace, type) =>
		{
			if (type == LogType.Log || type == LogType.Warning)
				return;

			Logger.LogError($"{condition}\n{stackTrace}");
		};

		try
		{
			Logger = base.Logger;
			Logger.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is loaded!");

			AGM.AlternativeGameModes.Add("ARCHIPELAGO", ArchipelagoRandomizerMod.Instance.OnFileCreated);

			harmony = new Harmony("deathsdoor.archipelagorandomizer");
			harmony.PatchAll();
			ShopAndPlanting.Init();
			PauseTracker.Init();
			GoalHud.Init();
			InputRescue.Init();
			OnUpdate += WindowMode.Update;
			UIManager.Instance.AddOptionsMenuItems();
			UIManager.Instance.CheckPluginVersion();
			WindowMode.Apply();

			InitStatus = 1;


		}
		catch (System.Exception err)
		{
			InitStatus = 2;
			throw err;
		}
	}

	private void Update()
	{
		try
		{
			UIManager.ShowPendingNotifications();
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Showing notifications failed: {e.Message}");
		}
		// Each on its own, so one failing doesn't stop the others (the F8 input rescue among them)
		if (OnUpdate != null)
		{
			foreach (System.Delegate handler in OnUpdate.GetInvocationList())
			{
				try
				{
					((UnityAction)handler)();
				}
				catch (System.Exception e)
				{
					Logger.LogError($"Update of {handler.Method.DeclaringType?.Name} failed: {e.Message}");
				}
			}
		}
	}

	private static void DisableItemChangerShortcutDoorTriggerOverride()
	{
		// For Entrance Randomization, we have to wrap IC's ShortcutDoor Trigger Prefix with some additional code to prevent receiving checks when coming through a door
		// Thus, we unpatch it here and then redo the patch in EntranceRandomizer.cs
		Instance.harmony.Unpatch(AccessTools.Method(typeof(ShortcutDoor), nameof(ShortcutDoor.Trigger)), HarmonyPatchType.Prefix, "deathsdoor.itemchanger");
	}

	private void OnApplicationQuit()
	{
		Preloader.Instance.Dispose();
		WindowMode.OnQuit();
	}

	public static Coroutine StartRoutine(IEnumerator routine)
	{
		return Instance.StartCoroutine(routine);
	}
}

#nullable disable