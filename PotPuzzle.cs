using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDoor.ArchipelagoRandomizer;

/// <summary>
/// Randomize Pot Puzzle: the Garden of Love chessboard (PotChess) wants five pots broken in a given order. The
/// apworld picks them (slot data "pot_puzzle": [column, row] pairs, column 0..4 west to east, row 0..4 south to
/// north); this sets PotChess.secretIdList to them and redraws the Old Photograph's diagram to match.
/// </summary>
[HarmonyPatch]
internal static class PotPuzzle
{
	private const string PhotoTextureName = "trinketsTexture1";
	private const string PaintedName = PhotoTextureName + "_ap";

	private static string paintedFor;
	private static Texture2D painted;
	// Materials whose texture was swapped, with the texture they had
	private static readonly Dictionary<Material, Texture> swapped = [];

	/// <summary>The randomized order, or null for the vanilla puzzle</summary>
	private static List<(int column, int row)> Order()
	{
		if (!Archipelago.Instance.IsConnected()
			|| !Archipelago.Instance.TryGetSlotData("pot_puzzle", out object value)
			|| value is not JArray squares
			|| squares.Count == 0)
		{
			return null;
		}
		List<(int, int)> order = [];
		foreach (JToken square in squares)
		{
			if (square is JArray pair && pair.Count == 2)
			{
				order.Add(((int)pair[0], (int)pair[1]));
			}
		}
		return order.Count == 5 ? order : null;
	}

	[HarmonyPrefix, HarmonyPatch(typeof(PotChess), nameof(PotChess.Start))]
	private static void SetSolution(PotChess __instance)
	{
		try
		{
			List<(int column, int row)> order = Order();
			if (order == null || __instance.potPositions == null)
			{
				return;
			}
			// Each position's square, from where it stands: columns by x, rows by z
			List<int> known = [];
			for (int i = 0; i < __instance.potPositions.Length; i++)
			{
				if (__instance.potPositions[i] != null)
				{
					known.Add(i);
				}
			}
			List<float> xs = Distinct(known.Select(i => __instance.potPositions[i].position.x));
			List<float> zs = Distinct(known.Select(i => __instance.potPositions[i].position.z));
			if (xs.Count != 5 || zs.Count != 5)
			{
				Logger.LogError($"Pot puzzle: expected a 5x5 board, found {xs.Count}x{zs.Count}; keeping the vanilla order");
				return;
			}
			int[] solution = new int[order.Count];
			for (int n = 0; n < order.Count; n++)
			{
				int found = known.FindIndex(i =>
					Rank(xs, __instance.potPositions[i].position.x) == order[n].column
					&& Rank(zs, __instance.potPositions[i].position.z) == order[n].row);
				if (found < 0)
				{
					Logger.LogError($"Pot puzzle: no pot at column {order[n].column}, row {order[n].row}; keeping the vanilla order");
					return;
				}
				solution[n] = known[found];
			}
			Logger.Log($"Pot puzzle: order {string.Join(", ", order.Select(s => $"{"ABCDE"[s.column]}{s.row + 1}"))} (was ids {string.Join(", ", __instance.secretIdList ?? [])}, now {string.Join(", ", solution)})");
			__instance.secretIdList = solution;
		}
		catch (Exception e)
		{
			Logger.LogError($"Pot puzzle: could not set the order: {e}");
		}
	}

	private static List<float> Distinct(IEnumerable<float> values)
	{
		List<float> sorted = [];
		foreach (float v in values.OrderBy(v => v))
		{
			if (sorted.Count == 0 || v - sorted[sorted.Count - 1] > 1f)
			{
				sorted.Add(v);
			}
		}
		return sorted;
	}

	private static int Rank(List<float> sorted, float value)
	{
		int best = 0;
		for (int i = 1; i < sorted.Count; i++)
		{
			if (Math.Abs(sorted[i] - value) < Math.Abs(sorted[best] - value))
			{
				best = i;
			}
		}
		return best;
	}

	private static int checkedFrame = -1;

	// The inventory's collectables (the Old Photograph among them) as they are shown. The photograph's material is
	// shared, so look the materials up once per opening rather than through each cell's renderers
	[HarmonyPostfix, HarmonyPatch(typeof(UICollectableCell), nameof(UICollectableCell.OnEnable))]
	private static void UpdatePhotograph()
	{
		if (checkedFrame == Time.frameCount)
		{
			return;
		}
		checkedFrame = Time.frameCount;
		try
		{
			List<(int column, int row)> order = Order();
			if (order == null && swapped.Count == 0)
			{
				return;
			}
			foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
			{
				if (material != null && material.HasProperty("_MainTex"))
				{
					Swap(material, order);
				}
			}
		}
		catch (Exception e)
		{
			Logger.LogError($"Pot puzzle: could not redraw the Old Photograph: {e}");
		}
	}

	private static void Swap(Material material, List<(int column, int row)> order)
	{
		Texture current = material.mainTexture;
		if (current == null)
		{
			return;
		}
		bool isOriginal = current.name == PhotoTextureName;
		bool isOurs = current.name == PaintedName;
		if (!isOriginal && !isOurs)
		{
			return;
		}
		if (order == null)
		{
			// A vanilla seed after a randomized one
			if (isOurs && swapped.TryGetValue(material, out Texture original))
			{
				material.mainTexture = original;
				swapped.Remove(material);
			}
			return;
		}
		Texture source = isOriginal ? current : swapped.TryGetValue(material, out Texture o) ? o : null;
		if (source == null)
		{
			return;
		}
		Texture2D texture = Painted(source, order);
		if (texture != null && current != texture)
		{
			swapped[material] = source;
			material.mainTexture = texture;
		}
	}

	private static Texture2D Painted(Texture source, List<(int column, int row)> order)
	{
		string key = string.Join(";", order.Select(s => $"{s.column},{s.row}"));
		if (painted != null && paintedFor == key)
		{
			return painted;
		}
		int width = source.width, height = source.height;
		// The texture isn't readable: draw it into a render texture and read that back
		RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
		RenderTexture previous = RenderTexture.active;
		Texture2D copy = new(width, height, TextureFormat.RGBA32, true, false);
		try
		{
			Graphics.Blit(source, rt);
			RenderTexture.active = rt;
			copy.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
		}
		finally
		{
			RenderTexture.active = previous;
			RenderTexture.ReleaseTemporary(rt);
		}
		Color32[] pixels = copy.GetPixels32();
		PhotoPainter.Paint(pixels, width, height, order);
		copy.SetPixels32(pixels);
		copy.Apply(true, true);
		copy.name = PaintedName;
		copy.wrapMode = source.wrapMode;
		copy.filterMode = source.filterMode;
		copy.anisoLevel = source.anisoLevel;
		// Another seed's drawing: everything showing it gets the new one
		foreach (Material material in swapped.Keys.ToList())
		{
			if (material == null)
			{
				swapped.Remove(material);
			}
			else if (material.mainTexture == painted)
			{
				material.mainTexture = copy;
			}
		}
		if (painted != null)
		{
			UnityEngine.Object.Destroy(painted);
		}
		painted = copy;
		paintedFor = key;
		Logger.Log($"Pot puzzle: redrew the Old Photograph ({width}x{height})");
		return copy;
	}
}
