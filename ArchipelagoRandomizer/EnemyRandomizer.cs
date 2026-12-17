using BepInEx.Configuration;
using HarmonyLib;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace DDoor.ArchipelagoRandomizer;

internal class EnemyRandomizer : MonoBehaviour
{
	/* List of enemies that have been removed (kept as a reference in case they make a comeback)
	 * 
	 * _E_PLAGUE_KNIGHT_SlowFire
	 *		Scene: lvl_SailorMountain
	 *		Reason: Their pathfinding doesn't work often times, and they'll get stuck on walls during chase state
	*/

	public enum EnemyType
	{
		BatBlack,
		BatWhite,
		Brute,
		BruteGold,
		DekuScrub,
		Dodger,
		Fireplant,
		FireplantNoHookshot,
		Ghoul,
		GhoulLongRange,
		GhoulRapid,
		GrimaceKnight,
		Grunt,
		GruntFrog,
		GruntGrave,
		GruntPot,
		GruntRedeemer,
		GruntRedeemerIndoor,
		GruntYeti,
		Headroller,
		HeadrollerHeadless,
		Jumper,
		Knight,
		KnightGreenPlague,
		Lurker,
		LurkerMother,
		Mage,
		MageFire,
		MagePlague,
		MagePlagueSingleshot,
		MageRedPurple,
		PlagueKnight,
		Plant,
		PotMimicAvariceExplode,
		PotMimicAvariceMagic,
		PotMimicAvariceMelee,
		PotMimicExplode,
		PotMimicMagic,
		PotMimicMelee,
		ServantAll,
		ServantBomb,
		ServantFire,
		ServantHookshot,
		SlimeBig,
		SlimeBigGreen,
		SlimeMed,
		SlimeMedGreen,
		SlimeSmall,
		SlimeSmallGreen,
	}

	private static EnemyRandomizer instance;
	private static readonly Array enemyValues = Enum.GetValues(typeof(EnemyType));
	private Dictionary<string, EnemyData[]> enemiesToCache;
	// Scenes whose enemies are in the Preloader's cache; it lives for the whole game session
	private static readonly HashSet<string> cachedEnemyScenes = new();
	private readonly Dictionary<EnemyType, EnemyData> enemyTypeLookup = new();
	private readonly Dictionary<EnemyType, ConfigEntry<bool>> enemyTypeEnabled = [];
	private List<string> enemiesToNotReplaceOld;
	private List<NoReplaceData> enemiesToNotReplace;
	private bool hasSpawnedFireColumn;

	public static EnemyRandomizer Instance => instance;

	private void Awake()
	{
		instance = this;
		enemiesToCache = new()
		{
			{"AVARICE_WAVES_Secret", [
				new EnemyData { type = EnemyType.Lurker, name = "_E_LURKER", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.Knight, name = "_E_KNIGHT", weightTier = EnemyData.WeightTier.Tier4 },
				new EnemyData { type = EnemyType.MageRedPurple, name = "_E_MAGE_REDPURPLE Variant", weightTier = EnemyData.WeightTier.Tier2 },
				new EnemyData { type = EnemyType.BruteGold, name = "_E_BRUTE_GOLD Variant", weightTier = EnemyData.WeightTier.Tier3 },
				new EnemyData { type = EnemyType.GruntRedeemerIndoor, name = "_E_GRUNT_Redeemer_Indoor Variant", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.MagePlagueSingleshot, name = "_E_MAGE_Plague_SingleShot", weightTier = EnemyData.WeightTier.Tier2 },
				new EnemyData { type = EnemyType.BatWhite, name = "_E_BAT_White", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.GhoulRapid, name = "_E_GHOUL_Rapid Variant", weightTier = EnemyData.WeightTier.Tier2 },
				new EnemyData { type = EnemyType.LurkerMother, name = "_E_LURKER_MOTHER", weightTier = EnemyData.WeightTier.Tier3 },
			]},
			{"lvl_Forest", [
				new EnemyData { type = EnemyType.DekuScrub, name = "_E_DEKU_SCRUB", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.Plant, name = "_E_PLANT", weightTier = EnemyData.WeightTier.Tier1 },
			]},
			{"lvl_Graveyard", [
				new EnemyData { type = EnemyType.GruntRedeemer, name = "_E_GRUNT_Redeemer", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.GruntGrave, name = "_E_GRUNT_Grave Variant", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.BatBlack, name = "_E_BAT_Black Variant", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.HeadrollerHeadless, name = "_E_HEADROLLER_HEADLESS Variant", weightTier = EnemyData.WeightTier.Tier1 },
			]},
			{"lvl_GrandmaGardens", [
				new EnemyData { type = EnemyType.SlimeMedGreen, name = "_E_Slime_med_GREEN Variant", weightTier = EnemyData.WeightTier.Tier2 },
				new EnemyData { type = EnemyType.SlimeSmallGreen, name = "_E_Slime_small_GREEN Variant", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.SlimeBigGreen, name = "_E_Slime_big_GREEN Variant", weightTier = EnemyData.WeightTier.Tier4 },
				new EnemyData { type = EnemyType.PotMimicAvariceExplode, name = "POT_Mimic_Explode_AVARICE Variant", weightTier = EnemyData.WeightTier.Tier2 },
				new EnemyData { type = EnemyType.PotMimicAvariceMagic, name = "POT_Mimic_Magic_AVARICE Variant", weightTier = EnemyData.WeightTier.Tier2 },
				new EnemyData { type = EnemyType.PotMimicAvariceMelee, name = "POT_Mimic_Melee_AVARICE Variant", weightTier = EnemyData.WeightTier.Tier2 },
			]},
			{"lvl_GrandmaMansion", [
				new EnemyData { type = EnemyType.PotMimicMagic, name = "POT_Mimic_Magic", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.PotMimicExplode, name = "POT_Mimic_Explode", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.PotMimicMelee, name = "POT_Mimic_Melee", weightTier = EnemyData.WeightTier.Tier1 },
			]},
			{"lvl_Swamp", [
				new EnemyData { type = EnemyType.FireplantNoHookshot, name = "_E_FIREPLANT_Nohookshot", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.GhoulLongRange, name = "_E_GHOUL_LongRange Variant", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.Grunt, name = "_E_GRUNT", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.MagePlague, name = "_E_MAGE_Plague Variant", weightTier = EnemyData.WeightTier.Tier3 },
			]},
			{"lvl_mountaintops", [
				new EnemyData { type = EnemyType.Brute, name = "_E_BRUTE", weightTier = EnemyData.WeightTier.Tier2 },
				new EnemyData { type = EnemyType.Fireplant, name = "_E_FIREPLANT", weightTier = EnemyData.WeightTier.Tier1 },
			]},
			{"AVARICE_WAVES_Fortress", [
				new EnemyData { type = EnemyType.SlimeSmall, name = "_E_Slime_small", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.Jumper, name = "_E_JUMPER", weightTier = EnemyData.WeightTier.Tier3 },
				new EnemyData { type = EnemyType.SlimeMed, name = "_E_Slime_med", weightTier = EnemyData.WeightTier.Tier2 },
				new EnemyData { type = EnemyType.GruntYeti, name = "_E_GRUNT_Yeti Variant", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.MageFire, name = "_E_MAGE_Fire Variant", weightTier = EnemyData.WeightTier.Tier2 },
			]},
			{"lvl_GrandmaBasement", [
				new EnemyData { type = EnemyType.SlimeBig, name = "_E_Slime_big", weightTier = EnemyData.WeightTier.Tier3 },
				new EnemyData { type = EnemyType.Headroller, name = "_E_HEADROLLER", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.PlagueKnight, name = "_E_PLAGUE_KNIGHT", weightTier = EnemyData.WeightTier.Tier2 },
			]},
			{"TEST_AREA", [
				new EnemyData { type = EnemyType.Mage, name = "_E_MAGE", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.GruntPot, name = "_E_GRUNT_Pot Variant", weightTier = EnemyData.WeightTier.Tier1 },
				new EnemyData { type = EnemyType.GrimaceKnight, name = "_E_GRIMACE_KNIGHT", weightTier = EnemyData.WeightTier.Tier4 },
				new EnemyData { type = EnemyType.Dodger, name = "_E_DODGER", weightTier = EnemyData.WeightTier.Tier3 },
				new EnemyData { type = EnemyType.KnightGreenPlague, name = "_E_KNIGHT_GreenPlague", weightTier = EnemyData.WeightTier.Tier5 },
				new EnemyData { type = EnemyType.Ghoul, name = "_E_GHOUL", weightTier = EnemyData.WeightTier.Tier1 },
			]},
			{"lvl_SilentServant_Fight", [
				new EnemyData { type = EnemyType.ServantAll, name = "_E_SERVANT_All", weightTier = EnemyData.WeightTier.Tier5 },
				new EnemyData { type = EnemyType.ServantBomb, name = "_E_SERVANT_Bombs", weightTier = EnemyData.WeightTier.Tier5 },
				new EnemyData { type = EnemyType.ServantFire, name = "_E_SERVANT_FIRE Variant", weightTier = EnemyData.WeightTier.Tier5 },
				new EnemyData { type = EnemyType.ServantHookshot, name = "_E_SERVANT_Hookshot Variant", weightTier = EnemyData.WeightTier.Tier5 },
			]},
			{"boss_Frog", [
				new EnemyData { type = EnemyType.GruntFrog, name = "_E_GRUNT_Frog", weightTier = EnemyData.WeightTier.Tier1 },
			]},
		};
		enemiesToNotReplace = new()
		{
			new NoReplaceData { scene = "lvlconnect_Mansion_Basement" }, // Excludes enemies in the glass vials
			new NoReplaceData { scene = "lvl_GrandmaBasement", parentName = "GameObject" }, // Excludes enemies in the glass vials
			new NoReplaceData { scene = "lvl_SilentServant_Fight" },
			new NoReplaceData { scene = "lvl_Graveyard", name = "redeemer_BOSS" },
			new NoReplaceData { scene = "lvl_Graveyard", name = "redeemer_cutscene" },
			new NoReplaceData { scene = "lvl_Graveyard", name = "BOSS_GraveDigger" },
			new NoReplaceData { scene = "lvl_Tutorial" },
			new NoReplaceData { scene = "lvl_HallOfDoors_BOSSFIGHT" },
			new NoReplaceData { scene = "boss_betty" },
			new NoReplaceData { scene = "lvl_Arena" },
			new NoReplaceData { scene = "boss_Grandma" },
			new NoReplaceData { scene = "boss_Frog" },
			new NoReplaceData { scene = "OldCrowVoid" },
			new NoReplaceData { scene = "lvl_SilentServants" },
			new NoReplaceData { scene = "_CREDITS" },
		};

		// Setup enemyType -> EnemyData lookup dict
		foreach (EnemyData[] dataArr in enemiesToCache.Values)
		{
			foreach (EnemyData data in dataArr)
			{
				if (!enemyTypeLookup.ContainsKey(data.type))
				{
					enemyTypeLookup.Add(data.type, data);
					enemyTypeEnabled[data.type] = Plugin.Instance.Config.Bind("Enemy Randomizer", data.type.ToString(), true, $"Enable enemy {data.type}");
				}
			}
		}
	}

	private void OnEnable()
	{
		Logger.Log("Enemy randomizer started!");

		// Preload enemies (scenes already cached earlier in this game session are skipped)
		foreach (var kvp in enemiesToCache)
		{
			string sceneName = kvp.Key;
			EnemyData[] dataForEnemies = kvp.Value;
			if (cachedEnemyScenes.Contains(sceneName))
			{
				continue;
			}

			Preloader.Instance.AddObjectToCacheList(sceneName, () =>
			{
				List<GameObject> enemies = new();

				foreach (EnemyData enemyData in dataForEnemies)
				{
					GameObject foundEnemy = Resources.FindObjectsOfTypeAll<AI_Brain>().FirstOrDefault(x => x.name == enemyData.name)?.gameObject;

					if (foundEnemy == null)
					{
						Logger.LogError($"During enemy rando preload, failed to find enemy\n    {enemyData.name}\n    in {sceneName}");
						continue;
					}

					foundEnemy.SetActive(true);

					// If MageFire, cache the fire column pool so it can attack
					if (enemyData.type == EnemyType.MageFire)
					{
						Preloader.CacheObject(GameObject.Find("_FIRE_COLUMN_POOL"));
					}

					// Modify silent servants
					if (foundEnemy.TryGetComponent(out AI_SilentServant ai))
					{
						DestroyImmediate(ai.GetComponentInChildren<CameraFocusObjectLimited>(true).gameObject);
						ai.hasHookshot = false;

						if (enemyData.type == EnemyType.ServantAll)
						{
							ai.hasAllPowers = false;
							ai.hasBombs = true;
							ai.hasFire = true;
						}
					}

					enemies.Add(foundEnemy);
				}

				cachedEnemyScenes.Add(sceneName);
				Logger.Log($"Finished caching enemies for scene {sceneName}!");
				return enemies.ToArray();
			});
		}

		Preloader.Instance.OnPreloadDone += AfterPreload;
	}

	private void OnDisable()
	{
		Preloader.Instance.OnPreloadDone -= AfterPreload;
		SceneManager.sceneLoaded -= SceneLoaded;
	}

	private void AfterPreload()
	{
		SceneManager.sceneLoaded += SceneLoaded;
	}

	private void SceneLoaded(Scene scene, LoadSceneMode _)
	{
		if (SceneManager.GetActiveScene().name == "TitleScreen") return;

		hasSpawnedFireColumn = false;
		ReplaceEnemiesInScene();
	}

	public GameObject SpawnEnemyAtPlayer(EnemyType enemyType)
	{
		Transform player = PlayerGlobal.instance.transform;
		Vector3 position = player.position - player.forward * 2f;
		GameObject newEnemy = Instantiate(GetEnemy(enemyType));
		newEnemy.transform.position = position;
		return newEnemy;
	}

	private void ReplaceEnemiesInScene()
	{
		Stopwatch sw = Stopwatch.StartNew();
		Scene scene = SceneManager.GetActiveScene();
		int replacementCount = 0;

		foreach (GameObject rootObj in scene.GetRootGameObjects())
		{
			foreach (Component comp in rootObj.GetComponentsInChildren<Component>(true))
			{
				GameObject replacement;

				switch (comp)
				{
					// Replace enemies that don't spawn from spawners
					case AI_Brain brain:
						if (TryGetEnemyReplacement(comp, out replacement))
						{
							Vector3 enemyPos = brain.transform.position;
							Transform enemyParent = brain.transform.parent;
							Destroy(brain.gameObject);
							GameObject newEnemy = Instantiate(replacement, enemyParent);
							newEnemy.transform.position = enemyPos;
						}

						break;
					// Replace enemies that spawn from spawners
					case WaveEnemy wave:
						if (TryGetEnemyReplacement(comp, out replacement))
						{
							wave.prefab = replacement;
						}

						break;
					// Replace enemies that spawn from eggs (Lurkers)
					case LurkerEgg egg:
						if (TryGetEnemyReplacement(comp, out replacement))
						{
							egg.contentsPrefab = replacement;
						}

						break;
					default:
						continue;
				}

				if (replacement != null)
				{
					replacementCount++;
					Logger.Log($"Replaced {comp.name} with {replacement.name}!");
				}
			}
		}

		sw.Stop();
		
		if (replacementCount > 0)
		{
			Logger.Log($"Took {sw.ElapsedMilliseconds}ms to replace {replacementCount} enemies in {scene.name}");
		}
	}

	private bool ShouldReplaceEnemy(Component comp)
	{
		foreach (NoReplaceData data in enemiesToNotReplace)
		{
			string scene = SceneManager.GetActiveScene().name;

			// Scene must match
			if (data.scene != scene)
				continue;

			if (data.brainType == null && data.position == null && string.IsNullOrEmpty(data.parentName) && string.IsNullOrEmpty(data.name))
			{
				Logger.Log($"Not replacing {comp.name} because scene {scene} is excluded.");
				return false;
			}

			// Exclude based on brain type
			if (data.brainType != null && data.brainType.IsInstanceOfType(comp))
			{
				Logger.Log($"Not replacing {comp.name} because enemy brain type is excluded.");
				return false;
			}

			// Exclude based on parent
			if (!string.IsNullOrEmpty(data.parentName) && comp.transform.parent != null && comp.transform.parent.name == data.parentName)
			{
				Logger.Log($"Not replacing {comp.name} because enemy parent is excluded.");
				return false;
			}

			// Exclude based on position
			if (data.position != null && comp.transform.position == data.position)
			{
				Logger.Log($"Not replacing {comp.name} because enemy position is excluded.");
				return false;
			}

			// Exclude based on enemy name
			if (!string.IsNullOrEmpty(data.name) && comp.name == data.name)
			{
				Logger.Log($"Not replacing {comp.name} because enemy name is excluded.");
				return false;
			}
		}

		return true;
	}

	private bool TryGetEnemyReplacement(Component comp, out GameObject replacement)
	{
		if (!ShouldReplaceEnemy(comp))
		{
			replacement = null;
			return false;
		}

		replacement = GetRandomEnemy(comp);
		return replacement != null;
	}

	private const string FixedSeedKey = "AP_EnemyRandoSeed";

	/// <summary>
	/// With Fixed Random Enemies on, the roll for an enemy only depends on the save and where the enemy is, so the same
	/// enemy comes back every time the area loads (respawn, death, loading zone, reloading the save). Off, it's random
	/// every time.
	/// </summary>
	private static int Roll(Component comp, int totalWeight)
	{
		if (!Archipelago.Instance.apConfig.EnemyRandoFixed || GameSave.currentSave == null)
		{
			return Random.Range(0, totalWeight);
		}

		// A number made once per save, so two saves of the same seed don't get the same enemies
		int saveSeed = GameSave.currentSave.GetCountKey(FixedSeedKey);
		if (saveSeed == 0)
		{
			saveSeed = Random.Range(1, int.MaxValue);
			GameSave.currentSave.SetCountKey(FixedSeedKey, saveSeed);
		}

		uint hash = Fnv(2166136261u, saveSeed.ToString());
		hash = Fnv(hash, SceneManager.GetActiveScene().name);
		hash = Fnv(hash, comp.GetType().Name);
		for (Transform t = comp.transform; t != null; t = t.parent)
		{
			hash = Fnv(hash, t.name);
			hash = Fnv(hash, t.GetSiblingIndex().ToString());
		}
		// Mix the bits before taking the remainder
		hash ^= hash >> 16;
		hash *= 0x7feb352d;
		hash ^= hash >> 15;
		return (int)(hash % (uint)totalWeight);

		static uint Fnv(uint hash, string text)
		{
			foreach (char c in text)
			{
				hash = (hash ^ c) * 16777619u;
			}
			return (hash ^ '/') * 16777619u;
		}
	}

	private GameObject GetRandomEnemy(Component comp)
	{
		List<EnemyData> enemies = enemyTypeLookup.Values.Where(data => enemyTypeEnabled[data.type].Value == true).ToList();
		int totalWeight = enemies.Sum(e => e.GetWeight());
		if (totalWeight <= 0)
		{
			return null;
		}
		int roll = Roll(comp, totalWeight);
		int cumulative = 0;

		foreach (EnemyData enemy in enemies)
		{
			cumulative += enemy.GetWeight();

			if (roll < cumulative)
			{
				// If MageFire, instantiate the fire column pool so it can attack
				if (!hasSpawnedFireColumn && enemy.type == EnemyType.MageFire)
				{
					Instantiate(Preloader.GetCachedObject<GameObject>("_FIRE_COLUMN_POOL"));
					hasSpawnedFireColumn = true;
				}

				return Preloader.GetCachedObject<GameObject>(enemy.name);
			}
		}

		return null;
	}

	private GameObject GetEnemy(EnemyType enemyType)
	{
		if (enemyTypeLookup.TryGetValue(enemyType, out EnemyData data))
		{
			// If MageFire, instantiate the fire column pool so it can attack
			if (!hasSpawnedFireColumn && enemyType == EnemyType.MageFire)
			{
				Instantiate(Preloader.GetCachedObject<GameObject>("_FIRE_COLUMN_POOL"));
				hasSpawnedFireColumn = true;
			}

			return Preloader.GetCachedObject<GameObject>(data.name);
		}

		Logger.LogError($"No enemy {enemyType} was found in cache list");
		return null;
	}

	private IEnumerator SilentServantDeath(AI_SilentServant servant)
	{
		yield return new WaitForSeconds(3);
		Destroy(servant.gameObject);
	}

	private struct EnemyData
	{
		public EnemyType type;
		public string name;
		public WeightTier weightTier;
		/// <summary>
		/// Set this greater than 0 to set a custom weight for this enemy
		/// </summary>
		public int weight = -1;

		public EnemyData() { }

		public int GetWeight()
		{
			return weight > 0 ? weight : (int)weightTier;
		}

		public enum WeightTier
		{
			Tier1 = 50,
			Tier2 = 30,
			Tier3 = 15,
			Tier4 = 5,
			Tier5 = 1,
		}

	}

	private struct NoReplaceData
	{
		public required string scene;
		public string name;
		public Vector3? position;
		public string parentName;
		public Type brainType;
	}

	[HarmonyPatch]
	private class Patches
	{
		// Removes the corpse of killed silent servants, as the cutscene that removes them doesn't play
		[HarmonyPostfix]
		[HarmonyPatch(typeof(AI_SilentServant), nameof(AI_SilentServant.OnDeath))]
		private static void SilentServantDeathRemoveCorpsePatch(AI_SilentServant __instance)
		{
			if (!Archipelago.Instance.IsConnected())
				return;

			Instance.StartCoroutine(Instance.SilentServantDeath(__instance));
		}

		// Spawns the randomized enemy whewn a Lurker (spider) egg explodes
		[HarmonyPrefix]
		[HarmonyPatch(typeof(LurkerEgg), nameof(LurkerEgg.Explode))]
		private static bool LurkerEggExplodePatch(LurkerEgg __instance, Vector3 source, float modifier = 1f)
		{
			if (!__instance.didExplode)
			{
				__instance.didExplode = true;
				Vector3 vector = __instance.transform.position - source;
				vector.Normalize();
				vector.x += Random.Range(-0.1f, 0.1f);
				vector.z += Random.Range(-0.1f, 0.1f);
				float y = Mathf.Atan2(vector.x, vector.z) * 57.29578f;
				GameObject gameObject = Instantiate(__instance.contentsPrefab, __instance.transform.position, Quaternion.Euler(0f, y, 0f));
				gameObject.transform.SetParent(GameRoom.GetCurrentContents());
				Destroy(__instance.gameObject);
				return false;
			}

			return true;
		}

		// Fixes boomerang throwers to not jump in place in scenes that don't have Node objects
		[HarmonyPostfix]
		[HarmonyPatch(typeof(AI_Jumper), nameof(AI_Jumper.SetState))]
		private static void BoomerangThrowerFixJumping(AI_Jumper __instance, AI_Brain.AIState newState)
		{
			if (newState == AI_Brain.AIState.Jump && !(bool)__instance.currentNode)
			{
				__instance.endJump = PlayerGlobal.instance.transform.position;
			}
		}
	}
}