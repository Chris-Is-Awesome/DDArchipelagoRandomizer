using System;
using System.Collections.Generic;
using UnityEngine;

namespace DDoor.ArchipelagoRandomizer;

/// <summary>
/// Redraws the chessboard on the back of the Old Photograph (in trinketsTexture1) with a new order: wipes the five
/// Roman numerals off their squares and writes I to V on the squares given.
/// Works on the texture's pixels (bottom row first, as Texture2D.GetPixels32 gives them), so it runs without Unity.
/// </summary>
internal static class PhotoPainter
{
	// Measured on the 2048x2048 texture, with y counted from the top. The board is hand drawn and slightly crooked, so
	// each light square has its own centre; (row, column) as drawn in the texture, 1..5 from its top left.
	private const float Reference = 2048f;
	private static readonly Dictionary<(int row, int col), Vector2> Centres = new()
	{
		[(1, 1)] = new(684.9f, 1587.7f), [(1, 3)] = new(764.8f, 1612.8f), [(1, 5)] = new(859.9f, 1635.0f),
		[(2, 2)] = new(710.8f, 1641.9f), [(2, 4)] = new(798.9f, 1665.9f),
		[(3, 1)] = new(652.7f, 1669.3f), [(3, 3)] = new(733.8f, 1696.3f), [(3, 5)] = new(834.4f, 1717.0f),
		[(4, 2)] = new(679.0f, 1726.1f), [(4, 4)] = new(765.8f, 1745.3f),
		[(5, 1)] = new(620.6f, 1752.2f), [(5, 3)] = new(697.7f, 1777.9f), [(5, 5)] = new(794.8f, 1803.2f),
	};
	// One square along a row and down a column
	private static readonly Vector2 ColumnStep = new(44.17f, 11.97f);
	private static readonly Vector2 RowStep = new(-16.35f, 41.4f);
	// Where the vanilla numerals are, and squares without one to copy the paper from
	private static readonly (int, int)[] VanillaNumerals = [(1, 3), (1, 5), (3, 3), (4, 2), (5, 1)];
	private static readonly (int, int)[] CleanSquares = [(1, 1), (2, 2), (2, 4), (3, 1), (3, 5), (4, 4), (5, 3), (5, 5)];
	private static readonly string[] Numerals = ["I", "II", "III", "IV", "V"];

	/// <summary>
	/// The photograph's square for a pot on the board: column 0..4 west to east, row 0..4 south to north.
	/// The texture is mirrored on the photograph, and its rows run along the board's columns.
	/// </summary>
	internal static (int row, int col) SquareFor(int column, int row) => (column + 1, 5 - row);

	internal static bool HasSquare(int column, int row) => Centres.ContainsKey(SquareFor(column, row));

	/// <param name="order">The five pots to break, in order, as (column, row)</param>
	internal static void Paint(Color32[] pixels, int width, int height, IList<(int column, int row)> order)
	{
		float scale = width / Reference;
		Color32[] source = (Color32[])pixels.Clone();

		Color32 ink = InkColour(source, width, height, scale);
		foreach ((int, int) square in VanillaNumerals)
		{
			(int, int) donor = CleanSquares[0];
			foreach ((int, int) clean in CleanSquares)
			{
				if (Distance(clean, square) < Distance(donor, square))
				{
					donor = clean;
				}
			}
			Wipe(pixels, source, width, height, scale, square, donor);
		}
		for (int i = 0; i < order.Count && i < Numerals.Length; i++)
		{
			(int, int) square = SquareFor(order[i].column, order[i].row);
			if (Centres.ContainsKey(square))
			{
				// Mirrored on the photograph: written backwards (I and V look the same either way)
				char[] text = Numerals[i].ToCharArray();
				Array.Reverse(text);
				Write(pixels, width, height, scale, square, new string(text), ink);
			}
		}
	}

	private static int Distance((int r, int c) a, (int r, int c) b) => (a.r - b.r) * (a.r - b.r) + (a.c - b.c) * (a.c - b.c);

	/// <summary>Calls back with every pixel of a square, and where it is in the square (-0.5..0.5 both ways)</summary>
	private static void ForSquare(int width, int height, float scale, (int, int) square, float reach, Action<int, int, float, float> pixel)
	{
		Vector2 centre = Centres[square] * scale;
		Vector2 a = ColumnStep * scale;
		Vector2 b = RowStep * scale;
		// Inverse of [a b]
		float det = a.x * b.y - b.x * a.y;
		int r = Mathf.CeilToInt((a.magnitude + b.magnitude) * reach) + 1;
		for (int y = (int)centre.y - r; y <= (int)centre.y + r; y++)
		{
			for (int x = (int)centre.x - r; x <= (int)centre.x + r; x++)
			{
				if (x < 0 || y < 0 || x >= width || y >= height)
				{
					continue;
				}
				float dx = x - centre.x, dy = y - centre.y;
				float u = (b.y * dx - b.x * dy) / det;
				float v = (-a.y * dx + a.x * dy) / det;
				if (Math.Abs(u) <= reach && Math.Abs(v) <= reach)
				{
					pixel(x, y, u, v);
				}
			}
		}
	}

	// y counted from the top -> index in pixels counted from the bottom row
	private static int Index(int x, int y, int width, int height) => (height - 1 - y) * width + x;

	private static Color32 InkColour(Color32[] source, int width, int height, float scale)
	{
		List<Color32> darkest = [];
		foreach ((int, int) square in VanillaNumerals)
		{
			List<Color32> inSquare = [];
			ForSquare(width, height, scale, square, 0.4f, (x, y, u, v) => inSquare.Add(source[Index(x, y, width, height)]));
			inSquare.Sort((p, q) => (p.r + p.g + p.b).CompareTo(q.r + q.g + q.b));
			darkest.AddRange(inSquare.GetRange(0, Math.Min(40, inSquare.Count)));
		}
		if (darkest.Count == 0)
		{
			return new Color32(132, 87, 66, 255);
		}
		int rs = 0, gs = 0, bs = 0;
		foreach (Color32 c in darkest)
		{
			rs += c.r; gs += c.g; bs += c.b;
		}
		return new Color32((byte)(rs / darkest.Count), (byte)(gs / darkest.Count), (byte)(bs / darkest.Count), 255);
	}

	/// <summary>Covers a square with the paper of another light square, fading in at the edges</summary>
	private static void Wipe(Color32[] pixels, Color32[] source, int width, int height, float scale, (int, int) square, (int, int) donor)
	{
		Vector2 offset = (Centres[donor] - Centres[square]) * scale;
		const float full = 0.36f, reach = 0.43f;
		ForSquare(width, height, scale, square, reach, (x, y, u, v) =>
		{
			int sx = Mathf.RoundToInt(x + offset.x), sy = Mathf.RoundToInt(y + offset.y);
			if (sx < 0 || sy < 0 || sx >= width || sy >= height)
			{
				return;
			}
			float edge = Math.Max(Math.Abs(u), Math.Abs(v));
			float alpha = edge <= full ? 1f : 1f - (edge - full) / (reach - full);
			int i = Index(x, y, width, height);
			pixels[i] = Color32.Lerp(source[i], source[Index(sx, sy, width, height)], alpha);
		});
	}

	// Strokes in square coordinates (-0.5..0.5, v down), per letter, and each letter's width
	private static readonly Dictionary<char, (Vector2, Vector2)[]> Glyphs = new()
	{
		['I'] = [(new(0f, -0.3f), new(0f, 0.3f))],
		['V'] = [(new(-0.13f, -0.3f), new(0f, 0.3f)), (new(0f, 0.3f), new(0.13f, -0.3f))],
	};
	private static readonly Dictionary<char, float> GlyphWidths = new() { ['I'] = 0.12f, ['V'] = 0.3f };

	private static void Write(Color32[] pixels, int width, int height, float scale, (int, int) square, string text, Color32 ink)
	{
		const float gap = 0.06f, stroke = 0.07f, soft = 0.02f;
		float total = gap * (text.Length - 1);
		foreach (char c in text)
		{
			total += GlyphWidths[c];
		}
		List<(Vector2, Vector2)> strokes = [];
		float left = -total / 2;
		foreach (char c in text)
		{
			float middle = left + GlyphWidths[c] / 2;
			foreach ((Vector2 from, Vector2 to) in Glyphs[c])
			{
				strokes.Add((from + new Vector2(middle, 0), to + new Vector2(middle, 0)));
			}
			left += GlyphWidths[c] + gap;
		}
		ForSquare(width, height, scale, square, 0.5f, (x, y, u, v) =>
		{
			Vector2 p = new(u, v);
			float d = float.MaxValue;
			foreach ((Vector2 from, Vector2 to) in strokes)
			{
				Vector2 ab = to - from;
				float t = Mathf.Clamp01(Vector2.Dot(p - from, ab) / Vector2.Dot(ab, ab));
				d = Math.Min(d, (p - (from + t * ab)).magnitude);
			}
			if (d < stroke)
			{
				int i = Index(x, y, width, height);
				pixels[i] = Color32.Lerp(pixels[i], ink, Math.Min(1f, (stroke - d) / soft));
			}
		});
	}
}
