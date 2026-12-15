using HarmonyLib;
using MagicUI.Core;
using MagicUI.Elements;
using UnityEngine;

namespace DDoor.ArchipelagoRandomizer.UI;

/// <summary>
/// Text shown on top of the pause menu (see PauseTracker): the doors and stats panel, and the small hint that says
/// how to open it
/// </summary>
internal class TrackerPanel(string name, bool isHint) : CustomUI
{
	private TextObject textObj;

	protected override string Name { get; set; } = name;
	protected override BackgroundSpriteType BackgroundType { get; set; } = isHint ? BackgroundSpriteType.None : BackgroundSpriteType.Border;
	protected override HorizontalAlignment HorizontalAlignment { get; set; } = isHint ? HorizontalAlignment.Left : HorizontalAlignment.Center;
	protected override VerticalAlignment VerticalAlignment { get; set; } = isHint ? VerticalAlignment.Bottom : VerticalAlignment.Center;
	protected override Padding Padding { get; set; } = isHint ? new Padding(40, 0, 0, 30) : new Padding(0);
	protected override bool Persist { get; set; } = true;
	protected override bool DoFade { get; set; } = false;

	public void Show(string text)
	{
		if (!IsShowing)
		{
			base.Show();
			BringToFront();
		}
		if (textObj != null && textObj.Text != text)
		{
			textObj.Text = text;
		}
	}

	/// <summary>
	/// MagicUI canvases draw at sorting order 0, under the pause menu's canvas (order 5) and its blur. The game's
	/// highest canvas order is 10, so 100 draws above all of them.
	/// </summary>
	private void BringToFront()
	{
		Canvas canvas = layoutRoot?.Canvas != null ? layoutRoot.Canvas.GetComponent<Canvas>() : null;
		if (canvas != null)
		{
			canvas.sortingOrder = 100;
		}
	}

	/// <summary>For the log: what the panel's canvas is doing</summary>
	public string Describe()
	{
		if (layoutRoot == null || layoutRoot.Canvas == null)
		{
			return $"{Name}: not created";
		}
		Canvas canvas = layoutRoot.Canvas.GetComponent<Canvas>();
		return $"{Name}: active {layoutRoot.Canvas.activeInHierarchy}, showing {IsShowing}, order {canvas?.sortingOrder}, "
			+ $"mode {canvas?.renderMode}, opacity {layoutRoot.Opacity}, text '{textObj?.Text?.Length}' chars";
	}

	protected override void Create()
	{
		base.Create();
		textObj = new TextObject(layoutRoot, $"{Name}_Text")
		{
			Text = "",
			FontSize = isHint ? 24 : 28,
			MaxWidth = 1100,
			TextAlignment = HorizontalAlignment.Left,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Top,
			Padding = isHint ? new Padding(0) : new Padding(40, 30),
		};
		rootPanel.Child = textObj;
		if (!isHint)
		{
			AddBackdrop();
		}
	}

	/// <summary>
	/// The border sprite's middle is see-through, so the pause menu behind showed through the text. The panel's own
	/// background image becomes a solid dark rectangle, and the border is drawn again on top of it as a child.
	/// </summary>
	private void AddBackdrop()
	{
		try
		{
			// Panel.backgroundObj is MagicUI's Image element; its GameObject has the Unity Image that draws the border
			MagicUI.Elements.Image element = AccessTools.Field(typeof(Panel), "backgroundObj")?.GetValue(rootPanel) as MagicUI.Elements.Image;
			UnityEngine.UI.Image background = element?.GameObject != null ? element.GameObject.GetComponent<UnityEngine.UI.Image>() : null;
			if (element == null || background == null)
			{
				Logger.LogError("Tracker panel: no background image to make solid");
				return;
			}
			Sprite borderSprite = background.sprite;
			UnityEngine.UI.Image.Type borderType = background.type;
			// Set through MagicUI so a later layout pass doesn't put the border sprite back
			Texture2D white = Texture2D.whiteTexture;
			element.Sprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(0.5f, 0.5f));
			element.Tint = new Color(0.04f, 0.04f, 0.05f, 1f);

			GameObject border = new($"{Name}_Border", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
			border.layer = background.gameObject.layer;
			border.transform.SetParent(background.transform, false);
			border.transform.SetAsFirstSibling();
			RectTransform rect = border.GetComponent<RectTransform>();
			rect.anchorMin = Vector2.zero;
			rect.anchorMax = Vector2.one;
			rect.offsetMin = Vector2.zero;
			rect.offsetMax = Vector2.zero;
			UnityEngine.UI.Image image = border.GetComponent<UnityEngine.UI.Image>();
			image.sprite = borderSprite;
			image.type = borderType;
			image.raycastTarget = false;
		}
		catch (System.Exception e)
		{
			Logger.LogError($"Tracker panel backdrop failed: {e}");
		}
	}

}
