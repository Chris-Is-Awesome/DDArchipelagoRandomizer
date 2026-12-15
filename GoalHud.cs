using DDoor.ArchipelagoRandomizer.UI;
using MagicUI.Core;
using MagicUI.Elements;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DDoor.ArchipelagoRandomizer;

#nullable enable
/// <summary>
/// Show Goal Progress (Options Menu, on by default): a small block in the bottom right corner with each goal of the
/// seed, whether it's done, and for counting goals how far along it is (seeds planted, shrines, Shiny Things,
/// tablets). Hidden while paused (the pause tracker has the full counts), during cutscenes and on the title screen.
/// </summary>
internal static class GoalHud
{
	private const float RefreshInterval = 1f;
	private static readonly HudPanel panel = new();
	private static float nextRefresh;
	private static bool shown;

	internal static void Init()
	{
		Plugin.Instance.OnUpdate += Update;
	}

	private static bool ShouldShow()
	{
		if (Archipelago.Instance == null || !Archipelago.Instance.IsConnected() || !Archipelago.Instance.apConfig.ShowGoalHud)
		{
			return false;
		}
		if (PlayerGlobal.instance == null || SceneManager.GetActiveScene().name == "TitleScreen")
		{
			return false;
		}
		UIMenuPauseController pause = UIMenuPauseController.instance;
		if (pause != null && pause.IsPaused())
		{
			return false;
		}
		return Cutscene.locker == null;
	}

	private static void Update()
	{
		try
		{
			if (!ShouldShow())
			{
				if (shown)
				{
					panel.Hide();
					shown = false;
				}
				return;
			}
			if (shown && Time.unscaledTime < nextRefresh)
			{
				return;
			}
			nextRefresh = Time.unscaledTime + RefreshInterval;
			string text = ProgressTracker.GoalSummary();
			if (text.Length == 0)
			{
				if (shown)
				{
					panel.Hide();
					shown = false;
				}
				return;
			}
			panel.Show(text);
			shown = true;
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Goal progress display failed: {e}");
			Plugin.Instance.OnUpdate -= Update;
		}
	}

	private sealed class HudPanel : CustomUI
	{
		private TextObject? textObj;

		protected override string Name { get; set; } = "GoalHud";
		protected override BackgroundSpriteType BackgroundType { get; set; } = BackgroundSpriteType.None;
		protected override HorizontalAlignment HorizontalAlignment { get; set; } = HorizontalAlignment.Right;
		protected override VerticalAlignment VerticalAlignment { get; set; } = VerticalAlignment.Bottom;
		protected override Padding Padding { get; set; } = new Padding(0, 0, 40, 30);
		protected override bool Persist { get; set; } = true;
		protected override bool DoFade { get; set; } = false;

		public void Show(string text)
		{
			if (!IsShowing)
			{
				base.Show();
			}
			if (textObj != null && textObj.Text != text)
			{
				textObj.Text = text;
			}
		}

		protected override void Create()
		{
			base.Create();
			textObj = new TextObject(layoutRoot, $"{Name}_Text")
			{
				Text = "",
				FontSize = 20,
				MaxWidth = 500,
				TextAlignment = HorizontalAlignment.Right,
				HorizontalAlignment = HorizontalAlignment.Right,
				VerticalAlignment = VerticalAlignment.Bottom,
				Padding = new Padding(0),
			};
			rootPanel.Child = textObj;
		}
	}
}
