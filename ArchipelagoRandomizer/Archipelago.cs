using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.Models;
using Archipelago.MultiClient.Net.Packets;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using IC = DDoor.ItemChanger;

namespace DDoor.ArchipelagoRandomizer;

internal class Archipelago
{
	public static event Action OnConnected;
	public static event Action OnDisconnected;
	private static readonly Archipelago instance = new();
	private readonly APSaveData[] apSaveDataSlots =
	[
		APSaveData.Load(1),
		APSaveData.Load(2),
		APSaveData.Load(3)
	];
	internal APConfig apConfig = APConfig.LoadAPConfig();
	private readonly UIManager uiManager = UIManager.Instance;
	private Dictionary<string, object> slotData;
	private IEnumerator checkItemsReceived;
	private IEnumerator incomingItemHandler;
	private IEnumerator outgoingItemHandler;
	private ConcurrentQueue<(ItemInfo item, int index)> incomingItems;
	private ConcurrentQueue<ItemInfo> outgoingItems;
	private int itemIndex;
	private bool isConnected;
	internal bool IsConnected() => isConnected;
	private bool hasCompleted;

	public static Archipelago Instance => instance;
	public ArchipelagoSession Session { get; private set; }
	public PlayerInfo CurrentPlayer
	{
		get
		{
			if (Session == null)
			{
				return null;
			}

			return Session.Players.GetPlayerInfo(Session.ConnectionInfo.Slot);
		}
	}
	public List<ItemRandomizer.ItemPlacement> ScoutedPlacements { get; private set; }

	private Archipelago() { }

	public async Task<LoginSuccessful> Connect(APSaveData apSaveData)
	{
		Session = ArchipelagoSessionFactory.CreateSession(apSaveData.URL, apSaveData.Port);
		string message;

		LoginResult loginResult = Session.TryConnectAndLogin(
			"Death's Door",
			apSaveData.SlotName,
			ItemsHandlingFlags.AllItems,
			password: apSaveData.Password,
			requestSlotData: true
		);

		switch (loginResult)
		{
			case LoginFailure failure:
				string errors = string.Join(", ", failure.Errors);
				message = $"Failed to connect to Archipelago: {errors}";
				uiManager.ShowNotification(message);
				throw new LoginValidationException(message);
			case LoginSuccessful success:

				if (apSaveData.Seed != "" && apSaveData.Seed != Session.RoomState.Seed)
				{
					// Reject if the saved data has the wrong seed (TODO: possibly other validation?)

					message = $"Failed to connect to Archipelago: Saved data has a different seed than the server. Each new room needs a new save.";
					uiManager.ShowNotification(message);
					throw new LoginValidationException(message);
				}
				await OnSocketOpened(success, apSaveData);
				Logger.Log($"Successfully connected to Archipelago at {apSaveData.URL}:{apSaveData.Port} as {apSaveData.SlotName} on team {success.Team}. Have fun!");
				return success;
			default:
				message = $"Unexpected LoginResult type when connecting to Archipelago: {loginResult}";
				uiManager.ShowNotification(message);
				throw new LoginValidationException(message);
		}
	}

	public void Disconnect()
	{
		if (!isConnected)
		{
			return;
		}

		Session.Socket.DisconnectAsync();
	}

	public void Update()
	{
		if (!isConnected)
		{
			return;
		}

		checkItemsReceived?.MoveNext();

		if (CanPlayerReceiveItems())
		{
			incomingItemHandler?.MoveNext();
			outgoingItemHandler?.MoveNext();
			ItemRandomizer.Instance.itemNotificationHandler?.MoveNext();
			TrapManager.Instance.trapHandler?.MoveNext();
		}
	}

	public void SendLocationChecked(string locationName)
	{
		if (!isConnected)
		{
			return;
		}

		long locationId = Locations.ItemChangerLocationToAPLocationID(locationName);
		Session.Locations.CompleteLocationChecks(locationId);
	}

	/// <summary>Hints a location (shown in everyone's hint list, announced once)</summary>
	public void HintLocation(string locationName)
	{
		if (!isConnected)
		{
			return;
		}
		long locationId = Locations.ItemChangerLocationToAPLocationID(locationName);
		Session.Locations.ScoutLocationsAsync(HintCreationPolicy.CreateAndAnnounceOnce, locationId).ContinueWith(task =>
		{
			if (task.IsFaulted)
			{
				Logger.LogWarning($"Couldn't hint {locationName}: {task.Exception?.GetBaseException().Message}");
			}
		});
	}

	public void SendCompletion()
	{
		if (hasCompleted || !isConnected)
		{
			return;
		}

		Logger.Log("Goal completed. Sending completion...");
		StatusUpdatePacket statusUpdatePacket = new StatusUpdatePacket();
		statusUpdatePacket.Status = ArchipelagoClientState.ClientGoal;
		Session.Socket.SendPacket(statusUpdatePacket);
		hasCompleted = true;
	}

	public APSaveData GetAPSaveData()
	{
		int saveIndex = GetSaveIndex();
		return GetAPSaveDataForSlot(saveIndex);
	}

	public T GetSlotData<T>(string key)
	{
		object value = default(T);

		if (slotData == null || !slotData.TryGetValue(key, out value))
		{
			Logger.LogError($"No slot data with key '{key}' was found, returning null.");
			return (T)value;
		}

		return (T)value;
	}

	public bool TryGetSlotData(string key, out object value)
	{
		value = null;
		return slotData != null && slotData.TryGetValue(key, out value) && value != null;
	}

	private async Task OnSocketOpened(LoginSuccessful loginSuccess, APSaveData apSaveData)
	{
		slotData = loginSuccess.SlotData;
		itemIndex = TitleScreen.instance.saveMenu.saveSlots[TitleScreen.instance.saveMenu.index].saveFile.GetCountKey("AP_ItemsReceived");
		checkItemsReceived = CheckItemsReceieved();
		incomingItemHandler = IncomingItemHandler();
		outgoingItemHandler = OutgoingItemHandler();
		incomingItems = new ConcurrentQueue<(ItemInfo item, int index)>();
		outgoingItems = new ConcurrentQueue<ItemInfo>();
		Session.Socket.SocketClosed += OnSocketClosed;
		apSaveData.Seed = Session.RoomState.Seed;
		apSaveData.Save();

		Logger.Log("Slot data:");
		foreach (KeyValuePair<string, object> kvp in slotData)
		{
			Logger.Log($"     {kvp.Key}: {kvp.Value}");
		}

		//Load the ItemChanger SaveData early so that we can peek and see if we need to scout
		IC.SaveData.Load("slot" + apSaveData.SaveSlotIndex.ToString());
		IC.SaveData icSaveData = IC.SaveData.Open();
		if (icSaveData.UnnamedPlacements.Count == 0)
		{
			await ScoutAllLocations();
		}

		isConnected = true;
		SyncLocationsChecked(apSaveData);
		OnConnected?.Invoke();
	}

	private void OnSocketClosed(string reason)
	{
		isConnected = false;
		incomingItemHandler = null;
		outgoingItemHandler = null;
		incomingItems = new ConcurrentQueue<(ItemInfo item, int index)>();
		outgoingItems = new ConcurrentQueue<ItemInfo>();
		ItemRandomizer.Instance.itemNotifications = new ConcurrentQueue<ItemRandomizer.ItemNotification>();

		Session.Socket.SocketClosed -= OnSocketClosed;
		Session = null;

		// This runs on the connection's thread: compare without Unity's object check, which needs the main thread
		if ((object)PlayerGlobal.instance != null)
		{
			UIManager.Instance.ShowNotification("You were disconnected from Archipelago. Return to title screen to reconnect.\nAny items obtained now will be sent once you reconnect.");
		}

		OnDisconnected?.Invoke();
		Logger.Log("Disconnected from Archipelago!");
	}

	private void SyncLocationsChecked(APSaveData apSaveData)
	{
		// This resync now accounts for collect/same slot co-op/starting a new file
		// Some locations may be checked on server and not checked locally
		// We want to send out any locally checked locations (i.e. if lose connection during play), even if the server has more locations checked than us.
		foreach (string locationName in apSaveData.LocationsChecked)
		{
			long locationId = Locations.ItemChangerLocationToAPLocationID(locationName);
			if (!Session.Locations.AllLocationsChecked.Contains(locationId))
			{
				SendLocationChecked(locationName);
			}
		}
	}

	private IEnumerator CheckItemsReceieved()
	{
		while (isConnected)
		{
			if (Session.Items.Index > itemIndex)
			{
				ItemInfo item = Session.Items.AllItemsReceived[itemIndex];
				incomingItems.Enqueue((item, itemIndex));
				itemIndex++;
				yield return true;
			}
			else
			{
				yield return true;
				continue;
			}
		}
	}

	private IEnumerator IncomingItemHandler()
	{
		while (isConnected)
		{
			if (!incomingItems.TryPeek(out (ItemInfo item, int index) pendingItem))
			{
				yield return true;
				continue;
			}

			if (!apConfig.ReceiveItemsFast)
			{
				float timePreDelay = Time.time;
				while (Time.time - timePreDelay < (incomingItems.Count < 5 ? ItemRandomizer.Instance.itemNotificationDelay : 1))
				{
					yield return null;
				}
			}

			ItemInfo item = pendingItem.item;
			string itemItemChangerName = Items.APItemInfoToDDItemName(item);
			string locationName = Locations.APItemInfoToDDLocationName(item);
			ItemRandomizer.Instance.ReceivedItem(itemItemChangerName, locationName, item.Player);
			incomingItems.TryDequeue(out _);

			yield return true;
		}
	}

	private IEnumerator OutgoingItemHandler()
	{
		while (isConnected)
		{
			if (!outgoingItems.TryDequeue(out ItemInfo item))
			{
				yield return true;
				continue;
			}

			if (item.Player != CurrentPlayer)
			{
				Logger.Log($"Sent {item.ItemDisplayName} at {item.LocationDisplayName} to {item.Player.Name}");
			}

			yield return true;
		}
	}

	private async Task ScoutAllLocations()
	{
		ScoutedPlacements = [.. (await Session.Locations.ScoutLocationsAsync(
			[.. Session.Locations.AllLocations]
		)).Select(kvp => ItemPlacementForAPItemInfo(kvp.Value))];
	}

	private ItemRandomizer.ItemPlacement ItemPlacementForAPItemInfo(ItemInfo itemInfo)
	{
		// Split out for ScoutAllLocations() for debugging
		string item = Items.APItemInfoToDDItemName(itemInfo);
		string location = Locations.APItemInfoToDDLocationName(itemInfo);
		string forPlayer = itemInfo.Player.Name;
		bool isForAnotherPlayer = itemInfo.Player != CurrentPlayer;
		return new ItemRandomizer.ItemPlacement(item, location, forPlayer, isForAnotherPlayer);

	}

	private bool CanPlayerReceiveItems()
	{
		return (
			// !hasCompleted && // AP games can continue after goal
			PlayerGlobal.instance != null &&
			!PlayerGlobal.instance.InputPaused() &&
			PlayerGlobal.instance.IsAlive()
		);
	}
	internal void StorePosition(MapManager.PlayerCoords playerCoords)
    {
        if (!IsConnected())
        {
            return;
        }
        Session.DataStorage[$"{Session.ConnectionInfo.Slot}_{Session.ConnectionInfo.Team}_deathsdoor_coords"] = JObject.FromObject(playerCoords);
    }

	internal void StoreMap(string map)
    {
        if (!IsConnected())
        {
            return;
        }
		Session.DataStorage[$"{Session.ConnectionInfo.Slot}_{Session.ConnectionInfo.Team}_deathsdoor_map"] = map;
    }

	internal const string FoundEntrancesKey = "deathsdoor_found_entrances";

	// Read by Universal Tracker to connect the doors you have been through. Also includes what other games on the
	// same slot found (same slot co-op, restarted save files): the stored list is merged in.
	internal void StoreFoundEntrance(string newEntrance) => AddToStoredList(FoundEntrancesKey, [newEntrance]);

	// Read by Universal Tracker (apworld 0.4.0+) so doors already opened stop needing every key of their colour
	internal void StoreOpenedKeyDoors(List<string> openedDoors) => AddToStoredList("deathsdoor_opened_key_doors", openedDoors);

	// Read by Universal Tracker (apworld 0.4.0+) to grey out planted pots on the map
	internal void StorePlantedPots(List<string> plantedPots) => AddToStoredList("deathsdoor_planted_pots", plantedPots);

	/// <summary>
	/// Adds entries to a list in data storage (slot and team prefixed), writing only when something is new.
	/// Never waits for the server: what is already stored is fetched in the background the first time a key is used
	/// and merged into later writes. (Reading it synchronously froze the game for a server round trip every time a
	/// new pot was planted.)
	/// </summary>
	private void AddToStoredList(string keySuffix, List<string> entries)
	{
		if (!IsConnected())
		{
			return;
		}
		string key = $"{Session.ConnectionInfo.Slot}_{Session.ConnectionInfo.Team}_{keySuffix}";
		HashSet<string> known;
		lock (storedListCache)
		{
			if (!storedListCache.TryGetValue(key, out known))
			{
				known = storedListCache[key] = new HashSet<string>();
				FetchStoredList(key, known);
			}
			if (entries.All(known.Contains))
			{
				return;
			}
			known.UnionWith(entries);
		}
		WriteStoredList(key, known);
	}

	/// <summary>
	/// What this session knows of a stored list (slot and team prefixed). The first call starts fetching it from the
	/// server, so it can be empty or partial until that arrives.
	/// </summary>
	internal HashSet<string> GetStoredList(string keySuffix)
	{
		if (!IsConnected())
		{
			return new HashSet<string>();
		}
		string key = $"{Session.ConnectionInfo.Slot}_{Session.ConnectionInfo.Team}_{keySuffix}";
		lock (storedListCache)
		{
			if (!storedListCache.TryGetValue(key, out HashSet<string> known))
			{
				known = storedListCache[key] = new HashSet<string>();
				FetchStoredList(key, known);
			}
			return new HashSet<string>(known);
		}
	}

	private void FetchStoredList(string key, HashSet<string> known)
	{
		Session.DataStorage[key].GetAsync<JArray>().ContinueWith(task =>
		{
			if (task.IsFaulted || task.Result == null || !IsConnected())
			{
				return;
			}
			List<string> stored = task.Result.ToObject<List<string>>() ?? new List<string>();
			bool hadMore;
			lock (storedListCache)
			{
				hadMore = stored.Any(entry => !known.Contains(entry)) && known.Count > 0;
				known.UnionWith(stored);
			}
			// Something was written this session before the stored list arrived: write the merged list once more
			if (hadMore)
			{
				WriteStoredList(key, known);
			}
		});
	}

	private void WriteStoredList(string key, HashSet<string> known)
	{
		JArray merged;
		lock (storedListCache)
		{
			merged = JArray.FromObject(known.ToList());
		}
		Session.DataStorage[key] = merged; // sends a Set; doesn't wait for a reply
	}

	private readonly Dictionary<string, HashSet<string>> storedListCache = new();

	internal void ToggleDeathlink(bool newValue)
	{
		apConfig.DeathLinkEnabled = newValue;
		apConfig.SaveAPConfig();
	}

	internal bool InitializeDeathlinkToggle()
	{
		return apConfig.DeathLinkEnabled;
	}

	internal void ToggleTrapLink(bool newValue)
	{
		apConfig.TrapLinkEnabled = newValue;
		apConfig.SaveAPConfig();
	}

	internal bool InitializeTrapLinkToggle()
	{
		return apConfig.TrapLinkEnabled;
	}

	internal void ToggleItemHandling(bool newValue)
	{
		apConfig.ReceiveItemsFast = newValue;
		apConfig.SaveAPConfig();
	}

	internal bool InitializeItemHandling()
	{
		return apConfig.ReceiveItemsFast;
	}

	internal void ToggleSkipCutscenes(bool newValue)
	{
		apConfig.SkipCutscenes = newValue;
		apConfig.SaveAPConfig();
	}

	internal bool InitializeSkipCutscenes()
	{
		return apConfig.SkipCutscenes;
	}

	internal void ToggleEnemyRando(bool newValue)
	{
		apConfig.EnemyRando = newValue;
		apConfig.SaveAPConfig();
	}

	internal bool InitializeEnemyRando()
	{
		return apConfig.EnemyRando;
	}

	internal void ToggleStayVisibleUnfocused(bool newValue)
	{
		apConfig.StayVisibleUnfocused = newValue;
		apConfig.SaveAPConfig();
		WindowMode.Apply(announce: true);
	}

	internal void ToggleGoalHud(bool newValue)
	{
		apConfig.ShowGoalHud = newValue;
		apConfig.SaveAPConfig();
	}

	internal bool InitializeGoalHud()
	{
		return apConfig.ShowGoalHud;
	}

	internal bool InitializeStayVisibleUnfocused()
	{
		return apConfig.StayVisibleUnfocused;
	}

	internal void ToggleEnemyRandoFixed(bool newValue)
	{
		apConfig.EnemyRandoFixed = newValue;
		apConfig.SaveAPConfig();
	}

	internal bool InitializeEnemyRandoFixed()
	{
		return apConfig.EnemyRandoFixed;
	}

	private APSaveData GetAPSaveDataForSlot(int saveIndex)
	{
		if (saveIndex > apSaveDataSlots.Length || saveIndex <= 0)
		{
			throw new IndexOutOfRangeException("Invalid save index");
		}
		return apSaveDataSlots[saveIndex - 1];
	}

	private static string GetAPSaveDataPath(int saveIndex) => $"{Application.persistentDataPath}/SAVEDATA/Save_slot{saveIndex}-Archipelago.json";

	private int GetSaveIndex()
	{
		return TitleScreen.instance != null
			? TitleScreen.instance.saveMenu.index + 1
			: int.Parse(GameSave.currentSave.saveId.Substring(4));
	}

	public void ClearAPSaveSlot(int saveIndex)
	{
		GetAPSaveDataForSlot(saveIndex).Clear();
	}

#nullable enable
	public class APSaveData
	{
		public string URL { get; set; } = "";
		public int Port { get; set; }
		public string SlotName { get; set; } = "";
		public string Password { get; set; } = "";
		public int SaveSlotIndex { get; set; }
		public string Seed { get; set; } = "";
		public List<string> LocationsChecked { get; } = [];

		public APSaveData(int saveIndex)
		{
			SaveSlotIndex = saveIndex;
		}

		public void Save()
		{
			string path = GetAPSaveDataPath(SaveSlotIndex);

			// Create file
			string json = JsonConvert.SerializeObject(this, Formatting.Indented);
			File.WriteAllText(path, json);
			Logger.Log($"Saved AP save data file at: {path}");
		}

		public static APSaveData Load(int saveIndex)
		{
			string path = GetAPSaveDataPath(saveIndex);

			APSaveData? apSaveData = null;

			// Create file
			if (File.Exists(path))
			{
				string json = File.ReadAllText(path);
				apSaveData = JsonConvert.DeserializeObject<APSaveData>(json);
			}
			apSaveData ??= new APSaveData(saveIndex);
			return apSaveData;
		}

		public void Clear()
		{
			Seed = "";
			LocationsChecked.Clear();
			Save();

			// Reset the loaded apSaveData to this instance
			Instance.apSaveDataSlots[SaveSlotIndex - 1] = this;
		}

		public void AddCheckedLocation(string location)
		{
			LocationsChecked.Add(location);
			Save();
		}
	}
#nullable disable

	public class APConfig
	{
		private static readonly string apConfigPath = $"{Application.persistentDataPath}/Archipelago_config.json";
		public bool DeathLinkEnabled { get; set; } = false;
		public bool TrapLinkEnabled { get; set; } = false;
		public bool ReceiveItemsFast { get; set; } = false;
		public bool SkipCutscenes { get; set; } = false;
		public bool EnemyRando { get; set; } = false;
		/// <summary>On: each enemy is randomized the same way every time in a save. Off: rerolled on every load of an area.</summary>
		public bool EnemyRandoFixed { get; set; } = false;
		/// <summary>In fullscreen, keep the game on screen when another window has focus</summary>
		public bool StayVisibleUnfocused { get; set; } = true;
		/// <summary>The goal progress line in the corner of the screen</summary>
		public bool ShowGoalHud { get; set; } = true;

		internal void SaveAPConfig()
		{
			string json = JsonConvert.SerializeObject(this);
			File.WriteAllText(apConfigPath, json);
		}

		internal static APConfig LoadAPConfig()
		{
			if (File.Exists(apConfigPath))
			{
				string json = File.ReadAllText(apConfigPath);
				return JsonConvert.DeserializeObject<APConfig>(json);
			}
			else
			{
				return new APConfig();
			}
		}
	}

	[HarmonyPatch]
	private class Patches
	{
		[HarmonyPostfix]
		[HarmonyPatch(typeof(SaveSlot), nameof(SaveSlot.EraseSave))]
		private static void Postfix(SaveSlot __instance)
		{
			Instance.ClearAPSaveSlot(int.Parse(__instance.saveId.Substring(__instance.saveId.Length - 1)));
		}
	}
}