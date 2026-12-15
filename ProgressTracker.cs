using Archipelago.MultiClient.Net.Models;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DDoor.ArchipelagoRandomizer;

#nullable enable
/// <summary>
/// Counts for the trackers (the pause tracker's Progress section and the goal line in the corner): Life Seeds
/// planted, Ancient Tablets of Knowledge received, Shiny Things, shrines and Ancient Tablet locations checked, and
/// how far along the goal is. None of these are shown by the game or by Universal Tracker.
/// </summary>
internal static class ProgressTracker
{
	internal const string Accent = "#FFD27A";
	internal const string Dim = "#9A9A9A";
	internal const string Done = "#8FD694";

	// AP location IDs of each collection (the apworld's location groups)
	private static readonly long[] ShrineIds = [400, 401, 402, 403, 404, 405, 406, 407, 450, 451, 452, 453, 454, 455, 456, 457];
	private static readonly long[] ShinyThingIds = Enumerable.Range(700, 24).Select(i => (long)i).ToArray();
	// The six tablets plus the three owls
	private static readonly long[] TabletIds = Enumerable.Range(800, 9).Select(i => (long)i).ToArray();

	// Locations that become goal events (no AP location) when that goal counts: then they're done once the goal is reached
	private const long RustyBelltowerKeyId = 717;
	private const long GreenTabletId = 802;

	private const int TotalPots = 50;
	private const int TotalTablets = 7;
	private const string TabletItemSuffix = "Ancient Tablet of Knowledge";

	internal readonly struct Count(int done, int total)
	{
		public readonly int Done = done;
		public readonly int Total = total;
		public bool Complete => Total > 0 && Done >= Total;
		public override string ToString() => $"{Done}/{Total}";
	}

	private static bool Connected => Archipelago.Instance != null && Archipelago.Instance.IsConnected() && Archipelago.Instance.Session != null;

	private static Count Checked(long[] ids)
	{
		if (!Connected)
		{
			return new Count(0, ids.Length);
		}
		ICollection<long> all = Archipelago.Instance.Session.Locations.AllLocations;
		ICollection<long> done = Archipelago.Instance.Session.Locations.AllLocationsChecked;
		int count = 0;
		foreach (long id in ids)
		{
			if (done.Contains(id))
			{
				count++;
			}
			else if (!all.Contains(id) && EventDone(id))
			{
				count++;
			}
		}
		return new Count(count, ids.Length);
	}

	private static bool EventDone(long id) => id switch
	{
		RustyBelltowerKeyId => GoalModifications.IsReached(GoalModifications.Ending.LordOfDoors),
		GreenTabletId => GoalModifications.IsReached(GoalModifications.Ending.GreenTablet),
		_ => false,
	};

	internal static Count Shrines() => Checked(ShrineIds);
	internal static Count ShinyThings() => Checked(ShinyThingIds);
	internal static Count TabletLocations() => Checked(TabletIds);

	/// <summary>Different Ancient Tablets of Knowledge received (from anyone, yourself included)</summary>
	internal static Count TabletsReceived()
	{
		if (!Connected)
		{
			return new Count(0, TotalTablets);
		}
		HashSet<string> names = new();
		foreach (ItemInfo item in Archipelago.Instance.Session.Items.AllItemsReceived)
		{
			string name = item.ItemName ?? "";
			if (name.EndsWith(TabletItemSuffix))
			{
				names.Add(name);
			}
		}
		return new Count(names.Count, TotalTablets);
	}

	internal static int Planted() => GameSave.GetSaveData()?.GetCountKey("plant_count") ?? 0;

	/// <summary>Life Seeds the Green Tablet door needs (the seed's Planted Pots Required)</summary>
	internal static int PotsForDoor()
	{
		if (Archipelago.Instance != null && Archipelago.Instance.TryGetSlotData("plant_pot_number", out object value) && value != null)
		{
			return System.Convert.ToInt32(value);
		}
		return TotalPots;
	}

	internal static Count PlantedForDoor() => new(Planted(), PotsForDoor());

	// ---------------------------------------------------------------- goals
	private static readonly Dictionary<GoalModifications.Ending, string> GoalNames = new()
	{
		{ GoalModifications.Ending.LordOfDoors, "Lord of Doors" },
		{ GoalModifications.Ending.TrueEnding, "True Ending" },
		{ GoalModifications.Ending.GreenTablet, "Green Tablet" },
		{ GoalModifications.Ending.HolyBird, "Holy Bird" },
		{ GoalModifications.Ending.Lorekeeper, "Lorekeeper" },
		{ GoalModifications.Ending.Truthseeker, "Truthseeker" },
	};

	internal readonly struct GoalLine(GoalModifications.Ending ending, string name, bool reached, Count? progress, string unit)
	{
		public readonly GoalModifications.Ending Ending = ending;
		public readonly string Name = name;
		public readonly bool Reached = reached;
		/// <summary>How far along a goal with something to count is (planted seeds, shrines, ...)</summary>
		public readonly Count? Progress = progress;
		public readonly string Unit = unit;
	}

	internal static (List<GoalLine> lines, int done, int needed) Goals()
	{
		List<GoalLine> lines = new();
		GoalModifications? goals = GoalModifications.Instance;
		if (goals == null || !Connected)
		{
			return (lines, 0, 0);
		}
		int done = 0;
		// In the order of the enum, so it reads the same every time
		foreach (GoalModifications.Ending ending in goals.CountingEndings.OrderBy(e => (int)e))
		{
			bool reached = GoalModifications.IsReached(ending);
			if (reached)
			{
				done++;
			}
			(Count? progress, string unit) = ending switch
			{
				GoalModifications.Ending.GreenTablet => ((Count?)PlantedForDoor(), "seeds planted"),
				GoalModifications.Ending.HolyBird => ((Count?)Shrines(), "shrines"),
				GoalModifications.Ending.Lorekeeper => ((Count?)ShinyThings(), "Shiny Things"),
				GoalModifications.Ending.Truthseeker => ((Count?)TabletLocations(), "tablets"),
				_ => ((Count?)null, ""),
			};
			lines.Add(new GoalLine(ending, GoalNames[ending], reached, progress, unit));
		}
		return (lines, done, goals.Needed);
	}

	// The tablets in the order the game's Truth puzzle uses, each in its own colour
	private static readonly (string colour, string hex)[] Tablets =
	[
		("Red", "#E8615C"),
		("Yellow", "#F2D24B"),
		("Green", "#6FD16F"),
		("Cyan", "#5FDDE0"),
		("Blue", "#5B8FF0"),
		("Purple", "#B07CF0"),
		("Pink", "#F58FCB"),
	];

	/// <summary>Which Ancient Tablets of Knowledge have been received, by colour</summary>
	internal static HashSet<string> TabletColoursReceived()
	{
		HashSet<string> colours = new();
		if (!Connected)
		{
			return colours;
		}
		foreach (ItemInfo item in Archipelago.Instance.Session.Items.AllItemsReceived)
		{
			string name = item.ItemName ?? "";
			if (name.EndsWith(TabletItemSuffix))
			{
				colours.Add(name.Split(' ')[0]);
			}
		}
		return colours;
	}

	/// <summary>
	/// The pause tracker's first section: one line per thing to keep track of. A line that counts for the goal says
	/// which goal, and turns green once that goal is reached. Goals with nothing to count (Lord of Doors, True Ending)
	/// get a line of their own.
	/// </summary>
	internal static void AppendProgress(StringBuilder sb)
	{
		(List<GoalLine> lines, int done, int needed) = Goals();
		Dictionary<GoalModifications.Ending, GoalLine> byEnding = lines.ToDictionary(l => l.Ending);

		if (lines.Count > 0)
		{
			sb.Append($"<b><size=32>Goal</size></b>  <color={(done >= needed ? Done : Accent)}>{done}/{needed} done</color>");
			if (needed < lines.Count)
			{
				sb.Append($"  <color={Dim}>({needed} of {lines.Count} needed)</color>");
			}
			foreach (GoalModifications.Ending ending in new[] { GoalModifications.Ending.LordOfDoors, GoalModifications.Ending.TrueEnding })
			{
				if (byEnding.TryGetValue(ending, out GoalLine line))
				{
					sb.Append($"\n{line.Name}: {(line.Reached ? $"<color={Done}>done</color>" : $"<color={Dim}>not yet</color>")}");
				}
			}
		}
		else
		{
			sb.Append("<b><size=32>Progress</size></b>");
		}

		int planted = Planted();
		int next = ShopAndPlanting.NextPlantingThreshold(planted);
		string seedNote = $"Green Tablet door: {PotsForDoor()}" + (next > 0 ? $", next planting check at {next}" : "");
		AppendLine(sb, "Life Seeds planted", new Count(planted, TotalPots), byEnding, GoalModifications.Ending.GreenTablet, seedNote);
		AppendLine(sb, "Shrines visited", Shrines(), byEnding, GoalModifications.Ending.HolyBird, null);
		AppendLine(sb, "Shiny Things found", ShinyThings(), byEnding, GoalModifications.Ending.Lorekeeper, null);
		AppendLine(sb, "Ancient Tablet locations", TabletLocations(), byEnding, GoalModifications.Ending.Truthseeker, "six tablets, three owls");

		AppendKeys(sb);

		HashSet<string> received = TabletColoursReceived();
		sb.Append($"\nAncient Tablets of Knowledge: {Value(new Count(received.Count, TotalTablets))}\n   ");
		foreach ((string colour, string hex) in Tablets)
		{
			sb.Append(received.Contains(colour)
				? $"<color={hex}><b>{colour}</b></color>  "
				: $"<color=#5A5A5A>{colour}</color>  ");
		}
	}

	// The coloured keys: how many of each exist, and their colour on the page
	private static readonly (string colour, int total, string hex)[] Keys =
	[
		("Pink", 5, "#F58FCB"),
		("Yellow", 3, "#F2D24B"),
		("Green", 4, "#6FD16F"),
	];

	/// <summary>Keys of each colour received (from anyone, yourself included)</summary>
	private static void AppendKeys(StringBuilder sb)
	{
		Dictionary<string, int> counts = new();
		if (Connected)
		{
			foreach (ItemInfo item in Archipelago.Instance.Session.Items.AllItemsReceived)
			{
				string name = item.ItemName ?? "";
				if (name.EndsWith(" Key"))
				{
					string colour = name.Substring(0, name.Length - " Key".Length);
					counts[colour] = counts.TryGetValue(colour, out int n) ? n + 1 : 1;
				}
			}
		}
		sb.Append("\nKeys received:  ");
		foreach ((string colour, int total, string hex) in Keys)
		{
			int got = counts.TryGetValue(colour, out int n) ? n : 0;
			string value = got >= total ? $"<color={Done}>{got}/{total}</color>" : $"{got}/{total}";
			sb.Append($"<color={hex}>{colour}</color> {value}   ");
		}
	}

	private static void AppendLine(StringBuilder sb, string label, Count count, Dictionary<GoalModifications.Ending, GoalLine> goals,
		GoalModifications.Ending ending, string? note)
	{
		bool isGoal = goals.TryGetValue(ending, out GoalLine goal);
		string value = isGoal && goal.Reached ? $"<color={Done}>{count}</color>" : Value(count);
		sb.Append($"\n{label}: {value}");
		List<string> notes = new();
		if (isGoal)
		{
			notes.Add(goal.Reached ? $"<color={Done}>{goal.Name} goal done</color>" : $"<color={Accent}>{goal.Name} goal</color>");
		}
		if (note != null)
		{
			notes.Add(note);
		}
		if (notes.Count > 0)
		{
			sb.Append($"  <color={Dim}>(</color>{string.Join($"<color={Dim}>, </color>", notes.Select(n => n.StartsWith("<") ? n : $"<color={Dim}>{n}</color>"))}<color={Dim}>)</color>");
		}
	}

	private static string Value(Count count) => $"<color={(count.Complete ? Done : Accent)}>{count}</color>";

	/// <summary>The one-line version for the corner of the screen</summary>
	internal static string GoalSummary()
	{
		(List<GoalLine> lines, int done, int needed) = Goals();
		if (lines.Count == 0)
		{
			return "";
		}
		StringBuilder sb = new();
		sb.Append($"<color={(done >= needed ? Done : Accent)}>Goal {done}/{needed}</color>");
		foreach (GoalLine line in lines)
		{
			sb.Append($"\n<color={(line.Reached ? Done : "#FFFFFF")}>{line.Name}</color>");
			if (line.Reached)
			{
				sb.Append($" <color={Done}>done</color>");
			}
			else if (line.Progress is Count p)
			{
				sb.Append($" <color={Accent}>{p}</color>");
			}
		}
		return sb.ToString();
	}
}
