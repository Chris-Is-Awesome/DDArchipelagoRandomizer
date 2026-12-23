using System;
using System.IO;
using UnityEngine;

namespace DDoor.ArchipelagoRandomizer;

/// <summary>
/// Borderless Fullscreen (mod option, on by default). Two parts:
/// - Fullscreen runs as a borderless window instead of exclusive fullscreen (switched at runtime).
/// - The game is built with Unity's "visible in background" setting off, so Unity hides even a borderless window
///   whenever another window gets focus. That setting lives in DeathsDoor_Data/globalgamemanagers and is only read
///   when the game starts, so the option switches that one byte and it applies from the next start. A "verify files"
///   or game update puts the original file back; the mod simply applies it again.
/// The byte is found by the bytes around it rather than a fixed position, so other stores' builds work too as long
/// as those bytes are the same; if they aren't found exactly once, the file is left alone.
/// </summary>
internal static class WindowMode
{
	// The bytes around PlayerSettings.visibleInBackground (at 4494 in the Epic build's 208188-byte globalgamemanagers)
	private static readonly byte[] Before = HexBytes("792e67616d6573000000010000000000");
	private static readonly byte[] After = HexBytes("01010000000000000000000000000000");

	private static bool pendingWrite;

	private static bool Wanted => Archipelago.Instance?.apConfig?.StayVisibleUnfocused ?? false;
	private static string FilePath => Path.Combine(Application.dataPath, "globalgamemanagers");

	private static byte[] HexBytes(string hex)
	{
		byte[] bytes = new byte[hex.Length / 2];
		for (int i = 0; i < bytes.Length; i++)
		{
			bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
		}
		return bytes;
	}

	/// <summary>At startup (Plugin.Awake), when the option is toggled, and again when the game closes if it couldn't write before</summary>
	internal static void Apply(bool announce = false)
	{
		try
		{
			string path = FilePath;
			if (!File.Exists(path))
			{
				return;
			}
			byte want = Wanted ? (byte)1 : (byte)0;
			using FileStream file = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
			byte[] all = new byte[file.Length];
			if (file.Read(all, 0, all.Length) != all.Length)
			{
				return;
			}
			int flagOffset = FindFlag(all);
			if (flagOffset < 0)
			{
				Logger.Log($"Borderless Fullscreen: this game build's settings file ({all.Length} bytes) isn't one the mod knows, not changing it");
				return;
			}
			byte current = all[flagOffset];
			if (current != 0 && current != 1)
			{
				return;
			}
			pendingWrite = false;
			if (current == want)
			{
				return;
			}
			file.Seek(flagOffset, SeekOrigin.Begin);
			file.WriteByte(want);
			Logger.Log($"Borderless Fullscreen: visible in background set to {want == 1} (at {flagOffset} of {all.Length} bytes), applies from the next start");
			if (announce)
			{
				UIManager.Instance.ShowNotification("Restart the game for this to take effect");
			}
		}
		catch (IOException e)
		{
			// The game may still have the file open: try again when it closes
			pendingWrite = true;
			Logger.Log($"Borderless Fullscreen: will try again when the game closes ({e.Message})");
			if (announce)
			{
				UIManager.Instance.ShowNotification("This takes effect after restarting the game");
			}
		}
		catch (Exception e)
		{
			Logger.LogError($"Borderless Fullscreen failed: {e.Message}");
		}
	}

	/// <summary>Where the flag is: the one place with exactly these bytes around a 0 or 1, or -1</summary>
	private static int FindFlag(byte[] all)
	{
		int found = -1;
		int span = Before.Length + 1 + After.Length;
		for (int i = 0; i + span <= all.Length; i++)
		{
			if (!Matches(all, i, Before))
			{
				continue;
			}
			int flag = i + Before.Length;
			if (all[flag] > 1 || !Matches(all, flag + 1, After))
			{
				continue;
			}
			if (found >= 0)
			{
				// Not unique: don't guess
				return -1;
			}
			found = flag;
		}
		return found;
	}

	private static bool Matches(byte[] all, int at, byte[] pattern)
	{
		for (int i = 0; i < pattern.Length; i++)
		{
			if (all[at + i] != pattern[i])
			{
				return false;
			}
		}
		return true;
	}

	private static float nextCheck;
	private static bool announcedSwitch;

	/// <summary>Plugin.OnUpdate: fullscreen as a borderless window while the option is on</summary>
	internal static void Update()
	{
		if (Time.unscaledTime < nextCheck)
		{
			return;
		}
		nextCheck = Time.unscaledTime + 1f;
		if (!Wanted || !Screen.fullScreen || Screen.fullScreenMode != FullScreenMode.ExclusiveFullScreen)
		{
			return;
		}
		Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
		if (!announcedSwitch)
		{
			announcedSwitch = true;
			Logger.Log("Borderless Fullscreen: switched exclusive fullscreen to a borderless window");
		}
	}

	/// <summary>Plugin.OnApplicationQuit</summary>
	internal static void OnQuit()
	{
		if (pendingWrite)
		{
			Apply();
		}
	}
}
