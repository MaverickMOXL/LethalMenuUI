using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
// 反编译产物里到处是 (Object) 强转：System.Object 与 UnityEngine.Object 同名，必须显式指向后者。
using Object = UnityEngine.Object;

namespace LethalMenuUI;

internal static class PlayerCardUi
{
	private class Card
	{
		public RectTransform Slot;

		public RectTransform Bg;

		public RectTransform AvatarFrame;

		public RectTransform Name;

		public RectTransform Profile;

		public RectTransform Kick;

		public RectTransform Mute;

		// 音量控制条：[麦克风图标] [滑条] [50%] [√]
		// 图标负责解释"这条在调你能听到的这个人的声音大小"，输入框给精确百分比（输入 90 = 90%），
		// 勾按钮才真正把数值写回音量链路 —— 光敲数字不点勾不生效，避免半截输入被误当指令。
		public RectTransform VolRoot;

		public RectTransform VolMic;

		public RectTransform VolField;

		public Image VolFieldImg;

		public TMP_Text VolText;

		public RectTransform VolApply;

		public Image VolApplyImg;

		// 勾是两条粗线拼出来的，不指望字体里有 √（换个字体就变豆腐块）。
		public RectTransform VolCheckA;

		public RectTransform VolCheckB;

		public bool VolBound;

		public bool VolReady;

		public RectTransform Slider;

		public RectTransform Line;

		public RectTransform Ring;

		public Image ProfileImg;

		public Image Avatar;

		public Image MuteImg;

		// 滑条的填充块：静音时压暗、正常时亮橙，让"静音生效了"一眼看得出来。
		public Image FillImg;

		// 自己那张卡片左侧的橙色竖条：一排卡片长得一样，得有个东西告诉玩家"这是我"。
		public RectTransform SelfMark;

		public Sprite ProfileSprite;

		public ulong SteamId;

		public TMP_Text NameTmp;

		public TMP_Text ProfileLabel;

		public TMP_Text KickLabel;

		public TMP_Text MuteLabel;

		public Slider SliderComp;

		// 本机玩家那一条：原版对自己的滑条是直接隐藏的（自己听不到自己），
		// 摆出来只会被当成"拖了没反应"，所以单独标出来做禁用态。
		public bool Local;

		// 静音是"本地听感开关"，不再靠把滑条拖到 0 来实现：
		// 滑条 0 在游戏里等价于 -80dB 没错，但原版每帧会把 value/maxValue 覆盖回 playerVoiceVolumes，
		// 0 写进去是 0dB（原音量），所以拖到底也照样能听见。
		public bool Muted;

		public bool MuteBound;

		public bool SliderDressed;

		// 原版音量拉条可能被包在一个独立容器里（PlayerListSlot.volumeSliderContainer）。
		// 非 Vanilla 主题下我们把滑条本体搬到卡片上、容器整条隐藏，否则游戏里会同时出现两条拉条。
		// SliderHost 记住原父级，切回 Vanilla 时原样塞回去，不改动原版层级。
		public Transform SliderHost;

		public bool SliderDetached;

		// 已经挂上音量监听的滑条对象：卡片重建后滑条可能换实例，靠它判断要不要补挂。
		public Slider SliderBoundTo;

		// 外观过渡器：卡片底色 / 滑条填充 / 静音底各一条通道，避免逐帧硬切。
		public StateTransition BgState;

		public Color BgWant;

		public StateTransition FillState;

		public Color FillWant;

		public StateTransition MuteState;

		public Color MuteWant;

		// 原版滑条子图（Background / Fill / Handle）被改色改圆角前的快照，切回 Vanilla 时逐项写回。
		public List<Image> SliderImgs;

		public List<Color> SliderColors;

		public List<Sprite> SliderSprites;

		public List<Image.Type> SliderTypes;

		// 这张卡对应的 playerListSlots 下标缓存，省掉每帧反查。
		public int SlotCache = -1;

	}

	private class Panel
	{
		public Transform List;

		public RectTransform Image;

		public RectTransform Header;

		public TMP_Text HeaderText;

		public RectTransform Viewport;

		public RectTransform Content;

		public RectMask2D Mask;

		public Image ScrollBar;

		public Image ScrollTrack;

	}

	// ================= 卡片配色（0.0.2 起统一从 ThemeUi 令牌派生）=================
	// 之前这里是一整组写死的深蓝/深红/纯白，和主菜单、ESC、设置页各说各话；
	// 现在全部改成按主题取值的属性，切主题即时生效，且与其它面板共用同一套语义色。
	private static Color BtnGreen { get { return ThemeUi.Tokens.Success; } }

	// Profile 等中性操作按钮：统一暗色操作底（不再用一套孤立的蓝色）。
	private static Color BtnBlue { get { return ThemeUi.Tokens.SecondaryContainer; } }

	// 踢出 / 静音 / 离开确认等破坏性操作：统一危险语义暗底。
	private static Color BtnRed { get { return ThemeUi.Tokens.ErrorContainer; } }

	// 卡片底板与细边：Classic 是半透明暖炭卡片 + 淡橙细线，Minimal 无底板。
	private static Color CardBg { get { return ThemeUi.Tokens.SurfaceContainer; } }

	private static Color CardLine { get { return ThemeUi.Tokens.CardBorder; } }

	private static Color BarColor { get { return ThemeUi.Tokens.ScrollbarThumb; } }

	// 说话热条 / 滑条进度统一用主题橙。
	private static Color BarHotColor { get { return ThemeUi.Tokens.ScrollbarThumbHover; } }

	private static Color BarTrackColor { get { return ThemeUi.Tokens.ScrollbarTrack; } }

	// 船员标题下方分隔线：统一的主题弱分隔线。
	private static Color HeadLineColor { get { return ThemeUi.Tokens.DividerLine; } }

	// 头像框描边：Classic 主题橙，Minimal 无边框。
	private static Color AvatarRing { get { return ThemeUi.Tokens.AvatarRing; } }

	// 卡片内中性按钮底（静音 / 应用 / 音量框按钮）。
	private static Color BtnIdle { get { return ThemeUi.Tokens.SecondaryContainer; } }

	// 我们自建的细轨：极淡的一条白线，只用来标出可拖范围。
	private static Color SliderTrack { get { return ThemeUi.Tokens.SliderTrack; } }

	// 原版滑条自带的底槽：全透明，等于把它抹掉（用户明确要"背景透明"）。
	private static Color SliderBlank { get { return ThemeUi.Clear; } }

	// 滑条进度：主题橙（与边框、下划线同一根色）。
	private static Color SliderFill { get { return ThemeUi.Tokens.SliderFill; } }

	// 滑条被静音压掉时用的填充色：暗红，和危险语义同族但更闷，不抢眼。
	private static Color SliderFillMute { get { return ThemeUi.Tokens.SliderFillMute; } }

	private static Color ButtonLabel { get { return ThemeUi.Tokens.OnSurface; } }

	// 名字色：直接取自游戏里"玩家已死亡"名牌的红色（从截图取色约 RGB 251,72,52）。
	// 用户要求 ESC 列表里的名字跟死亡观战的名字一个色 —— 所以就用这一支红，
	// 不要再自己调暖白，暖白在暗底上跟原版那一套完全不是一个味道。
	private static Color NameRed { get { return ThemeUi.Tokens.Error; } }

	// 百分比输入框：平时一层极淡的白底（不抢滑条），编辑中切到主题橙半透底，
	// 玩家一眼就知道"现在敲的数字会写进这里"。
	private static Color FieldBg { get { return ThemeUi.Tokens.FieldBackground; } }

	private static Color FieldBgEdit { get { return ThemeUi.Tokens.FieldBackgroundEdit; } }

	// 麦克风图标与勾都用手绘小图，颜色统一是"比按钮文字再暗一点"的暖白。
	private static Color MicInk { get { return ThemeUi.Tokens.OnSurfaceVariantActions; } }

	// 卡片悬停底板：比常态高一档的表面色，鼠标扫过整卡微亮，与其它面板的 hover 语汇对齐。
	private static Color CardHoverBg { get { return ThemeUi.Tokens.SurfaceContainerHigh; } }

	// 按钮按下的压暗：只调透明度，不写死任何 RGB，始终跟随主题当前色。
	private static Color PressedInk { get { return ThemeUi.WithAlpha(Color.white, 1f - ThemeUi.StateAlphaPressed); } }

	// 同一时刻只允许一张卡的输入框处于编辑态：记槽位、记卡片、记已经敲进去的字符。
	// 键盘走 Input System 反射（游戏就是新输入系统，UnityEngine.Input 那套在这里是死的）。
	private static int _editSlot = -1;

	private static Card _editCard;

	private static string _editBuf = "";

	private static PropertyInfo _kbCurrent;

	private static PropertyInfo _kbItem;

	private static PropertyInfo _kbPressed;

	private static Type _kbKeyEnum;

	private static bool _kbReady;

	private static PropertyInfo _mouseCurrent;

	private static PropertyInfo _mouseLeft;

	private static PropertyInfo _mousePressed;

	private static bool _mouseReady;

	private static readonly Dictionary<int, Card> _cards;

	private static readonly List<Card> _live;

	private static Func<Vector2> _scrollNew;

	private static Func<Vector2> _posNew;

	private static bool _scrollOld;

	private static bool _posOld;

	private static bool _inputReady;

	private static readonly List<RectTransform> _slots;

	private static Transform _owner;

	private static Panel _panel;

	private static bool _nativeReverted;

	private static bool _maskAdded;

	// 底板（PlayerList/Image）的几何快照：LayoutPanel 会把底板改成「居中顶对齐 + 固定宽高」的卡片排版，
	// 原版这个节点是另一套锚点/尺寸，不记下来就还不回去，Vanilla 下会留着我们的排版外观。
	private static RectTransform _nativeImage;

	private static Vector2 _nativeImageAnchorMin;

	private static Vector2 _nativeImageAnchorMax;

	private static Vector2 _nativeImagePivot;

	private static Vector2 _nativeImageSizeDelta;

	private static Vector2 _nativeImagePos;

	private static bool _nativeImageSaved;

	private static RectTransform _nativeContent;

	private static Vector2 _nativeContentAnchorMin;

	private static Vector2 _nativeContentAnchorMax;

	private static Vector2 _nativeContentPivot;

	private static LayoutGroup _nativeContentLayout;

	private static bool _nativeContentLayoutOn;

	private static ContentSizeFitter _nativeContentFitter;

	private static bool _nativeContentFitterOn;

	private static ScrollRect _nativeScrollRect;

	private static bool _nativeScrollRectOn;

	private static Scrollbar _nativeScrollbar;

	private static bool _nativeScrollbarActive;

	private static TMP_Text _nativeHeader;

	private static string _nativeHeaderText;

	private static float _nativeHeaderSize;

	private static bool _nativeHeaderWrap;

	private static int _nativeHeaderAlign;

	private static int _nativeHeaderOverflow;

	private static bool _nativeHeaderSaved;

	private static float _scroll;

	private static float _scrollTarget;

	private static float _barHot;

	// 头像和 SteamId 不需要逐帧跟：读 SteamId 要走反射并装箱，头像本身也不会一帧一变。
	// 0.25 秒的节拍足够在有人中途加入时及时出图，同时把每秒的反射次数从 60 次砍到 4 次。
	private static float _avatarNext;

	private const float AvatarInterval = 0.25f;

	private static Type _gnmType;

	private static PropertyInfo _gnmInstance;

	private static PropertyInfo _lobbyProp;

	private static MethodInfo _lobbyGetData;

	private static FieldInfo _lobbyNameField;

	private static bool _roomResolved;

	private static float _nextRoom;

	private static string _room;

	private static Sprite _roundSprite;

	private static string _kickSig;

	private static readonly Dictionary<Type, FieldInfo> _steamFields;

	private static readonly Dictionary<int, ulong> _steamLast;

	private static readonly Dictionary<int, Component> _slotComps;

	private static float _lastWheelRaw;

	private static readonly float[] _scrollTrace;

	private static int _scrollTraceIdx;

	// 面板尺寸的"落地"值。打开 ESC 的头一帧，主按钮还没被 LethalMenuUI 改成横排，
	// MainButtonsTopY() 会给出原版竖排的旧值，底板高度封顶值能差出一大截；
	// 若直接拿它写进 sizeDelta，玩家看到的就是"界面先跳一下再归位"，也就是回弹。
	// 所以这里缓存上一次打开时的最终高度，封顶值不可用时先沿用缓存，可用时限速靠过去。
	private static float _imgW;

	private static float _imgH;

	private static float _capH;

	private static bool _panelSeen;
	// 底板为等主按钮位置而跳过的那一帧是否已用掉：只等一帧，
	// 万一主按钮位置始终拿不到，也照旧走限速跟随，不会让面板一直不显示。
	private static bool _panelWaited;

	/// <summary>锚点/轴心只在真的变了才写，避免每帧把 RectTransform 标脏引起布局重建抖动。</summary>
	private static void SetAnchorIfChanged(RectTransform rt, Vector2 min, Vector2 max, Vector2 pivot)
	{
		if ((Object)rt == (Object)null)
		{
			return;
		}
		if (rt.anchorMin != min)
		{
			rt.anchorMin = min;
		}
		if (rt.anchorMax != max)
		{
			rt.anchorMax = max;
		}
		if (rt.pivot != pivot)
		{
			rt.pivot = pivot;
		}
	}

	/// <summary>尺寸只在超过半个像素的变化时才写。</summary>
	private static void SetSizeIfChanged(RectTransform rt, float w, float h)
	{
		if ((Object)rt == (Object)null)
		{
			return;
		}
		Vector2 sizeDelta = rt.sizeDelta;
		if (Mathf.Abs(sizeDelta.x - w) > 0.5f || Mathf.Abs(sizeDelta.y - h) > 0.5f)
		{
			rt.sizeDelta = new Vector2(w, h);
		}
	}

	/// <summary>位置只在超过半个像素的变化时才写。</summary>
	private static void SetPosIfChanged(RectTransform rt, float x, float y)
	{
		if ((Object)rt == (Object)null)
		{
			return;
		}
		Vector2 anchoredPosition = rt.anchoredPosition;
		if (Mathf.Abs(anchoredPosition.x - x) > 0.5f || Mathf.Abs(anchoredPosition.y - y) > 0.5f)
		{
			rt.anchoredPosition = new Vector2(x, y);
		}
	}

	/// <summary>
	/// SetPos 的「不抖版」：锚点、尺寸、位置全部只在真的变了才写。
	/// LayoutCard 每帧都会重算一遍卡片几何，哪怕数值一模一样，直接写 RectTransform
	/// 也会把 Canvas 标脏 —— 滑条这类依赖自身矩形重算拖柄位置的组件就会跟着抖一下。
	/// 所以卡片内部一律走这里。
	/// </summary>
	private static void SetPosSoft(RectTransform rt, float x, float y, float w, float h)
	{
		if ((Object)rt == (Object)null)
		{
			return;
		}
		Vector2 half = new Vector2(0.5f, 0.5f);
		if (rt.anchorMin != half)
		{
			rt.anchorMin = half;
		}
		if (rt.anchorMax != half)
		{
			rt.anchorMax = half;
		}
		if (rt.pivot != half)
		{
			rt.pivot = half;
		}
		Vector2 sizeDelta = rt.sizeDelta;
		if (Mathf.Abs(sizeDelta.x - w) > 0.5f || Mathf.Abs(sizeDelta.y - h) > 0.5f)
		{
			rt.sizeDelta = new Vector2(w, h);
		}
		Vector2 pos = rt.anchoredPosition;
		if (Mathf.Abs(pos.x - x) > 0.5f || Mathf.Abs(pos.y - y) > 0.5f)
		{
			rt.anchoredPosition = new Vector2(x, y);
		}
	}

	internal static void Reset()
	{
		// 音量控制条挂在原版 Slot 上，而 Slot 不归我们销毁：卡片引用一清，控件就成了没人管的幽灵。
		// 所以清卡片之前先把它们逐个拆掉。
		foreach (KeyValuePair<int, Card> item in _cards)
		{
			// 过渡器也是没人管就出事：卡片引用一清，通道还会往已销毁的 Graphic 上写颜色。
			ClearCardTransitions(item.Value);
			if (item.Value != null && (Object)item.Value.VolRoot != (Object)null)
			{
				KillGo(item.Value.VolRoot);
				item.Value.VolRoot = null;
			}
		}
		CancelVolumeEdit();
		_cards.Clear();
		_live.Clear();
		_slots.Clear();
		_owner = null;
		_panel = null;
		_scroll = 0f;
		_scrollTarget = 0f;
		_barHot = 0f;
		_kickSig = "";
		// 面板尺寸的记忆跟着面板一起清掉；_capH 是上次打开时的封顶高度，
		// 故意不清：下次打开的第一帧就靠它顶住，避免先把底板撑大再压回。
		_panelSeen = false;
		_panelWaited = false;
		_imgW = 0f;
		_imgH = 0f;
	}

	internal static void RevertNative()
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Expected Obj, but got Unknown
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Expected Obj, but got Unknown
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Expected Obj, but got Unknown
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0103: Expected Obj, but got Unknown
		//IL_01b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bc: Expected Obj, but got Unknown
		//IL_0112: Unknown result type (might be due to invalid IL or missing references)
		//IL_011d: Expected Obj, but got Unknown
		//IL_0228: Unknown result type (might be due to invalid IL or missing references)
		//IL_0233: Expected Obj, but got Unknown
		//IL_01c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_013b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0146: Expected Obj, but got Unknown
		//IL_0249: Unknown result type (might be due to invalid IL or missing references)
		//IL_0254: Expected Obj, but got Unknown
		//IL_018b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0196: Expected Obj, but got Unknown
		//IL_0161: Unknown result type (might be due to invalid IL or missing references)
		//IL_016c: Expected Obj, but got Unknown
		//IL_027f: Unknown result type (might be due to invalid IL or missing references)
		//IL_028a: Expected Obj, but got Unknown
		//IL_01a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ac: Expected Obj, but got Unknown
		//IL_02d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e4: Expected Obj, but got Unknown
		if (_nativeReverted)
		{
			return;
		}
		_nativeReverted = true;
		if (_panel == null && !_nativeHeaderSaved && !_nativeImageSaved && (Object)_nativeContent == (Object)null && (Object)_nativeScrollRect == (Object)null)
		{
			return;
		}
		foreach (KeyValuePair<int, Card> card in _cards)
		{
			Card value = card.Value;
			if (value != null)
			{
				KillGo(value.Bg);
				KillGo(value.AvatarFrame);
				KillGo(value.Name);
				KillGo(value.Profile);
				KillGo(value.Kick);
				KillGo(value.Mute);
				// 音量控制条是本 Mod 自己建的，切回 Vanilla 必须自己拆干净，
				// 否则原版界面里会凭空多出一个麦克风和一个勾。
				KillGo(value.VolRoot);
				value.VolRoot = null;
				value.VolMic = null;
				value.VolField = null;
				value.VolFieldImg = null;
				value.VolText = null;
				value.VolApply = null;
				value.VolApplyImg = null;
				value.VolCheckA = null;
				value.VolCheckB = null;
				value.VolReady = false;
				value.VolBound = false;
				// 滑条本身是原版对象，不能跟着卡片一起销毁：先塞回原父级，切回 Vanilla 后原版还要用它。
				ReleaseSlider(value);
				KillGo(value.Line);
				KillGo(value.Ring);
				KillGo(value.SelfMark);
			}
		}
		if (!(_panel == null))
		{
			if (!((Object)_panel.Image == (Object)null))
			{
				Transform transform = ((Component)_panel.Image).transform;
				Transform val = transform.Find("LethalMenuUIScrollBar");
				if (!((Object)val == (Object)null))
				{
					Object.Destroy((Object)(object)((Component)val).gameObject);
				}
				Transform val2 = transform.Find("LethalMenuUIScrollTrack");
				if (!((Object)val2 == (Object)null))
				{
					Object.Destroy((Object)(object)((Component)val2).gameObject);
				}
			}
			if (_maskAdded && !((Object)_panel.Mask == (Object)null))
			{
				Object.Destroy((Object)_panel.Mask);
			}
		}
		// 底板几何还原：锚点/轴心/尺寸/位置都要还，否则 Vanilla 下留着的仍是我们的排版，
		// 表现就是底板宽度越界、与 ESC 主面板按钮区在几何上互相压着。
		if (_nativeImageSaved && !((Object)_nativeImage == (Object)null))
		{
			_nativeImage.anchorMin = _nativeImageAnchorMin;
			_nativeImage.anchorMax = _nativeImageAnchorMax;
			_nativeImage.pivot = _nativeImagePivot;
			_nativeImage.sizeDelta = _nativeImageSizeDelta;
			_nativeImage.anchoredPosition = _nativeImagePos;
			_nativeImage = null;
			_nativeImageSaved = false;
		}
		if (!((Object)_nativeContent == (Object)null))
		{
			_nativeContent.anchorMin = _nativeContentAnchorMin;
			_nativeContent.anchorMax = _nativeContentAnchorMax;
			_nativeContent.pivot = _nativeContentPivot;
			if ((Object)(object)_nativeContentLayout != (Object)null)
			{
				((Behaviour)_nativeContentLayout).enabled = _nativeContentLayoutOn;
			}
			if ((Object)(object)_nativeContentFitter != (Object)null)
			{
				((Behaviour)_nativeContentFitter).enabled = _nativeContentFitterOn;
			}
		}
		if (!((Object)_nativeScrollRect == (Object)null))
		{
			((Behaviour)_nativeScrollRect).enabled = _nativeScrollRectOn;
		}
		if (!((Object)_nativeScrollbar == (Object)null))
		{
			ScrollRect sr = _nativeScrollRect;
			((UnityEventBase)_nativeScrollbar.onValueChanged).RemoveAllListeners();
			if (!((Object)sr == (Object)null))
			{
				((UnityEvent<float>)(object)_nativeScrollbar.onValueChanged).AddListener((UnityAction<float>)((float v) =>
				{
					sr.verticalNormalizedPosition = v;
				}));
				sr.verticalScrollbar = _nativeScrollbar;
			}
			((Component)_nativeScrollbar).gameObject.SetActive(_nativeScrollbarActive);
		}
		if (_nativeHeaderSaved && !((Object)_nativeHeader == (Object)null))
		{
			_nativeHeader.text = _nativeHeaderText;
			_nativeHeader.fontSize = _nativeHeaderSize;
			_nativeHeader.enableWordWrapping = _nativeHeaderWrap;
			_nativeHeader.alignment = (TextAlignmentOptions)_nativeHeaderAlign;
			_nativeHeader.overflowMode = (TextOverflowModes)_nativeHeaderOverflow;
		}
		Reset();
		_nativeContent = null;
		_nativeContentLayout = null;
		_nativeContentFitter = null;
		_nativeScrollRect = null;
		_nativeScrollbar = null;
		_nativeHeader = null;
		_nativeHeaderSaved = false;
		_maskAdded = false;
		LethalMenuUIPlugin.L.LogInfo((object)"[LethalMenuUI] 主题=Vanilla：船员列表已还原为原版结构（卡片/自绘滚动条已摘除）");
	}

	private static void KillGo(RectTransform t)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		if (!((Object)t == (Object)null))
		{
			Object.Destroy((Object)(object)((Component)t).gameObject);
		}
	}

	internal static void Frame()
	{
		if (ThemeUi.Vanilla)
		{
			RevertNative();
			return;
		}
		_nativeReverted = false;
		SteamAvatar.Tick();
		RefreshAvatars();
		try
		{
			ScrollInput();
		}
		catch
		{
		}
		try
		{
			ScrollEase();
		}
		catch
		{
		}
		// 百分比输入框的键盘收字与"点别处即提交"都在这里处理。
		// 包一层 try：键盘读不到不该把整个 ESC 列表带崩。
		try
		{
			VolumeEditTick();
		}
		catch
		{
		}
		_barHot = Mathf.MoveTowards(_barHot, 0f, Time.unscaledDeltaTime * 2.2f);
	}

	private static float NormalizeWheel(float raw)
	{
		if (Mathf.Abs(raw) < 0.001f)
		{
			return 0f;
		}
		float num = raw;
		if (Mathf.Abs(num) > 4f)
		{
			num /= 120f;
		}
		return Mathf.Clamp(num, -3f, 3f);
	}

	private static void ScrollEase()
	{
		if (_panel != null)
		{
			float num = MaxScroll(_panel);
			_scrollTarget = Mathf.Clamp(_scrollTarget, 0f, num);
			float num2 = _scrollTarget - _scroll;
			if (Mathf.Abs(num2) < 0.05f)
			{
				_scroll = _scrollTarget;
			}
			else
			{
				float num3 = 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime);
				_scroll += num2 * Mathf.Clamp01(num3);
			}
			ApplyScroll(_panel);
			_scrollTrace[_scrollTraceIdx % _scrollTrace.Length] = _scroll;
			_scrollTraceIdx++;
		}
	}

	private static string ScrollTraceText()
	{
		int num = Mathf.Min(_scrollTraceIdx, _scrollTrace.Length);
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < num; i++)
		{
			float num2 = _scrollTrace[(_scrollTraceIdx - num + i) % _scrollTrace.Length];
			if (stringBuilder.Length > 0)
			{
				stringBuilder.Append(">");
			}
			stringBuilder.Append(num2.ToString("F0"));
		}
		return stringBuilder.ToString();
	}

	private static void RefreshAvatars()
	{
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Expected Obj, but got Unknown
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Expected Obj, but got Unknown
		if (_cards.Count == 0)
		{
			return;
		}
		// 节流：头像不是动画，0.25 秒刷一次就够，没必要每帧把每张卡都反射走一遍。
		float avatarNow = Time.unscaledTime;
		if (avatarNow < _avatarNext)
		{
			return;
		}
		_avatarNext = avatarNow + AvatarInterval;
		foreach (Card value in _cards.Values)
		{
			if (value != null && !((Object)value.Avatar == (Object)null) && !((Object)value.Slot == (Object)null))
			{
				SyncAvatar(value);
			}
		}
	}

	private static Vector2 MouseScroll()
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		EnsureInputReaders();
		if (_scrollNew != null)
		{
			try
			{
				return _scrollNew();
			}
			catch
			{
				_scrollNew = null;
			}
		}
		if (_scrollOld)
		{
			try
			{
				return new Vector2(0f, Input.mouseScrollDelta.y);
			}
			catch
			{
				_scrollOld = false;
			}
		}
		return Vector2.zero;
	}

	private static Vector2 MousePosition()
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		EnsureInputReaders();
		if (_posNew != null)
		{
			try
			{
				return _posNew();
			}
			catch
			{
				_posNew = null;
			}
		}
		if (_posOld)
		{
			try
			{
				return (Vector2)Input.mousePosition;
			}
			catch
			{
				_posOld = false;
			}
		}
		return Vector2.zero;
	}

	private static void EnsureInputReaders()
	{
		if (_inputReady)
		{
			return;
		}
		_inputReady = true;
		_scrollOld = true;
		_posOld = true;
		try
		{
			Type type = FindType("UnityEngine.InputSystem.Mouse");
			if (!(type == null))
			{
				PropertyInfo property = type.GetProperty("current", BindingFlags.Static | BindingFlags.Public);
				PropertyInfo property2 = type.GetProperty("scroll", BindingFlags.Instance | BindingFlags.Public);
				PropertyInfo property3 = type.GetProperty("position", BindingFlags.Instance | BindingFlags.Public);
				if (!(property == null))
				{
					_scrollNew = MakeVectorReader(property, property2);
					_posNew = MakeVectorReader(property, property3);
				}
			}
		}
		catch
		{
		}
	}

	private static Func<Vector2> MakeVectorReader(PropertyInfo current, PropertyInfo control)
	{
		if (current == null || control == null)
		{
			return null;
		}
		object obj = null;
		try
		{
			obj = current.GetValue(null, null);
		}
		catch
		{
			return null;
		}
		if (obj == null)
		{
			return null;
		}
		object value;
		try
		{
			value = control.GetValue(obj, null);
		}
		catch
		{
			return null;
		}
		if (value == null)
		{
			return null;
		}
		MethodInfo read = value.GetType().GetMethod("ReadValue", Type.EmptyTypes);
		if (read == null || read.ReturnType != typeof(Vector2))
		{
			return null;
		}
		return () =>
		{
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_004b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0045: Unknown result type (might be due to invalid IL or missing references)
			object value2 = current.GetValue(null, null);
			if (value2 == null)
			{
				return Vector2.zero;
			}
			object value3 = control.GetValue(value2, null);
			if (value3 == null)
			{
				return Vector2.zero;
			}
			object obj4 = read.Invoke(value3, null);
			return (obj4 is Vector2) ? ((Vector2)obj4) : Vector2.zero;
		};
	}

	private static void ScrollInput()
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Expected Obj, but got Unknown
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Expected Obj, but got Unknown
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Expected Obj, but got Unknown
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		if (_panel == null || (Object)_panel.Viewport == (Object)null || (Object)_panel.Content == (Object)null || !((Component)_panel.Viewport).gameObject.activeInHierarchy || (Object)_panel.Image == (Object)null)
		{
			return;
		}
		float num = NormalizeWheel(_lastWheelRaw = MouseScroll().y);
		if (Mathf.Abs(num) < 0.01f)
		{
			return;
		}
		float num2 = MaxScroll(_panel);
		if (!(num2 <= 0.5f) && IsPointerInList(MousePosition()))
		{
			float num3 = Mathf.Clamp(_scrollTarget - num * 48f, 0f, num2);
			if (!(Mathf.Abs(num3 - _scrollTarget) < 0.01f))
			{
				_scrollTarget = num3;
				_barHot = 1f;
			}
		}
	}

	internal static void DebugScroll(float dy, string tag)
	{
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0213: Unknown result type (might be due to invalid IL or missing references)
		//IL_0218: Unknown result type (might be due to invalid IL or missing references)
		if (_panel == null)
		{
			LethalMenuUIPlugin.L.LogWarning((object)("[LethalMenuUI] scrollprobe " + tag + " 面板为空"));
			return;
		}
		float num = MaxScroll(_panel);
		Vector2 screenPoint = MousePosition();
		string text = RectToScreenText(_panel.Image);
		string text2 = RectToScreenText(_panel.Viewport);
		bool flag = IsPointerInList(screenPoint);
		float num2;
		Rect rect;
		if (!((Object)(object)_panel.Viewport != (Object)null))
		{
			num2 = -1f;
		}
		else
		{
			rect = _panel.Viewport.rect;
			num2 = rect.height;
		}
		float num3 = num2;
		float num4;
		if (!((Object)(object)_panel.Content != (Object)null))
		{
			num4 = -1f;
		}
		else
		{
			rect = _panel.Content.rect;
			num4 = rect.height;
		}
		float num5 = num4;
		if (!Mathf.Approximately(dy, 0f) && num > 0.5f)
		{
			_scrollTarget = Mathf.Clamp(_scrollTarget - dy * 48f, 0f, num);
		}
		LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] scrollprobe " + tag + " dy=" + dy + " vpH=" + num3.ToString("F1") + " contentH=" + num5.ToString("F1") + " max=" + num.ToString("F1") + " scroll=" + _scroll.ToString("F1") + " target=" + _scrollTarget.ToString("F1") + " imageRect=" + text + " viewRect=" + text2 + " mouse=" + screenPoint.x.ToString("F0") + "," + screenPoint.y.ToString("F0") + " inside=" + flag + " wheel=" + MouseScroll().y + " wheelRaw=" + _lastWheelRaw.ToString("F1") + " trace=" + ScrollTraceText()));
	}

	private static Camera CanvasCam(RectTransform rt)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Expected Obj, but got Unknown
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		if ((Object)rt == (Object)null)
		{
			return null;
		}
		Canvas componentInParent = ((Component)rt).GetComponentInParent<Canvas>();
		if ((Object)componentInParent == (Object)null)
		{
			return null;
		}
		if ((int)componentInParent.renderMode == 0)
		{
			return null;
		}
		return componentInParent.worldCamera;
	}

	private static bool IsPointerInList(Vector2 screenPoint)
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Expected Obj, but got Unknown
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Expected Obj, but got Unknown
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		if (_panel == null)
		{
			return false;
		}
		if ((Object)_panel.Viewport != (Object)null && RectTransformUtility.RectangleContainsScreenPoint(_panel.Viewport, screenPoint, CanvasCam(_panel.Viewport)))
		{
			return true;
		}
		if ((Object)_panel.Image != (Object)null)
		{
			return RectTransformUtility.RectangleContainsScreenPoint(_panel.Image, screenPoint, CanvasCam(_panel.Image));
		}
		return false;
	}

	private static string RectToScreenText(RectTransform rt)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		if ((Object)rt == (Object)null)
		{
			return "<null>";
		}
		Camera val = CanvasCam(rt);
		Vector3[] array = new Vector3[4];
		rt.GetWorldCorners(array);
		Vector2 val2 = RectTransformUtility.WorldToScreenPoint(val, array[0]);
		Vector2 val3 = RectTransformUtility.WorldToScreenPoint(val, array[2]);
		return "[" + val2.x.ToString("F0") + "," + val2.y.ToString("F0") + "]-[" + val3.x.ToString("F0") + "," + val3.y.ToString("F0") + "]";
	}

	private static float MaxScroll(Panel p)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Expected Obj, but got Unknown
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Expected Obj, but got Unknown
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		if (p == null || (Object)p.Viewport == (Object)null || (Object)p.Content == (Object)null)
		{
			return 0f;
		}
		Rect rect = p.Viewport.rect;
		float height = rect.height;
		rect = p.Content.rect;
		float height2 = rect.height;
		if (height < 1f || height2 < 1f)
		{
			return 0f;
		}
		return Mathf.Max(0f, height2 - height);
	}

	private static void ApplyScroll(Panel p)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected Obj, but got Unknown
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		if (p != null && !((Object)p.Content == (Object)null))
		{
			float num = MaxScroll(p);
			_scroll = Mathf.Clamp(_scroll, 0f, num);
			_scrollTarget = Mathf.Clamp(_scrollTarget, 0f, num);
			Vector2 anchoredPosition = p.Content.anchoredPosition;
			if (!Mathf.Approximately(anchoredPosition.y, _scroll))
			{
				p.Content.anchoredPosition = new Vector2(anchoredPosition.x, _scroll);
			}
			SyncScrollBar(p, num);
		}
	}

	private static void SyncScrollBar(Panel p, float max)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Expected Obj, but got Unknown
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Expected Obj, but got Unknown
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0109: Unknown result type (might be due to invalid IL or missing references)
		//IL_0114: Expected Obj, but got Unknown
		//IL_015a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0177: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Unknown result type (might be due to invalid IL or missing references)
		//IL_0186: Unknown result type (might be due to invalid IL or missing references)
		//IL_0190: Unknown result type (might be due to invalid IL or missing references)
		//IL_0195: Unknown result type (might be due to invalid IL or missing references)
		//IL_019d: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0129: Unknown result type (might be due to invalid IL or missing references)
		//IL_013d: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b1: Unknown result type (might be due to invalid IL or missing references)
		if (p == null || (Object)p.ScrollBar == (Object)null)
		{
			return;
		}
		bool flag = max > 0.5f;
		if (((Component)p.ScrollBar).gameObject.activeSelf != flag)
		{
			((Component)p.ScrollBar).gameObject.SetActive(flag);
		}
		if ((Object)p.ScrollTrack != (Object)null && ((Component)p.ScrollTrack).gameObject.activeSelf != flag)
		{
			((Component)p.ScrollTrack).gameObject.SetActive(flag);
		}
		if (!flag)
		{
			return;
		}
		Rect rect = p.Viewport.rect;
		float height = rect.height;
		rect = p.Content.rect;
		float height2 = rect.height;
		if (!(height < 1f) && !(height2 < 1f))
		{
			float num = Mathf.Max(24f, height - 8f);
			float num2 = Mathf.Clamp(num * (height / height2), 18f, num);
			float num3 = ((max < 0.01f) ? 0f : Mathf.Clamp01(_scroll / max));
			if ((Object)p.ScrollTrack != (Object)null)
			{
				RectTransform rectTransform = ((Graphic)p.ScrollTrack).rectTransform;
				// 滚条这两块原来每次 Tick 都无条件重写几何：值一模一样也会把 Canvas 标脏，
				// 0.1 秒一次的 Dress 节拍正好把整块暂停菜单拖进「静止却在抖」的状态。
				SetSizeIfChanged(rectTransform, 12f, num);
				SetPosIfChanged(rectTransform, -8f, 4f);
			}
			RectTransform rectTransform2 = ((Graphic)p.ScrollBar).rectTransform;
			SetSizeIfChanged(rectTransform2, 8f, num2);
			SetPosIfChanged(rectTransform2, -10f, 4f - num3 * (num - num2));
			// 热度走 Standard 曲线缓动：滚动时亮起、停下回落都在同一族动效语言里。
			Color val = Color.Lerp(BarColor, BarHotColor, UiMotion.CurveValue(MotionCurve.StandardDecelerate, _barHot));
			if (((Graphic)p.ScrollBar).color != val)
			{
				((Graphic)p.ScrollBar).color = val;
			}
		}
	}

	internal static void Tick(Transform list)
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Expected Obj, but got Unknown
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Expected Obj, but got Unknown
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Expected Obj, but got Unknown
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_006a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e4: Expected Obj, but got Unknown
		if (ThemeUi.Vanilla)
		{
			RevertNative();
		}
		else
		{
			if ((Object)list == (Object)null)
			{
				return;
			}
			RectTransform val = (RectTransform)((list is RectTransform) ? list : null);
			if ((Object)val == (Object)null)
			{
				return;
			}
			if (_owner != list)
			{
				Reset();
				_owner = list;
			}
			Rect rect = val.rect;
			float width = rect.width;
			rect = val.rect;
			float height = rect.height;
			if (width < 80f || height < 80f)
			{
				return;
			}
			_slots.Clear();
			CollectSlots(list, 0);
			Panel panel = EnsurePanel(list);
			if (panel == null)
			{
				return;
			}
			LayoutPanel(panel, val);
			_live.Clear();
			for (int i = 0; i < _slots.Count; i++)
			{
				RectTransform val2 = _slots[i];
				if (!((Object)val2 == (Object)null) && ((Component)val2).gameObject.activeSelf)
				{
					Card card = EnsureCard(val2);
					if (card != null)
					{
						_live.Add(card);
					}
				}
			}
			LayoutCards(panel, width, height);
			UpdateHeader(panel);
			DressKickDialog(list);
		}
	}

	private static Panel EnsurePanel(Transform list)
	{
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Expected Obj, but got Unknown
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Expected Obj, but got Unknown
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_008e: Expected Obj, but got Unknown
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Expected Obj, but got Unknown
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Expected Obj, but got Unknown
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Expected Obj, but got Unknown
		//IL_015d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0168: Expected Obj, but got Unknown
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ca: Expected Obj, but got Unknown
		//IL_01e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f2: Expected Obj, but got Unknown
		//IL_016b: Unknown result type (might be due to invalid IL or missing references)
		//IL_017a: Expected Obj, but got Unknown
		//IL_017e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0189: Expected Obj, but got Unknown
		//IL_01f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0200: Expected Obj, but got Unknown
		//IL_024e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0259: Expected Obj, but got Unknown
		//IL_00e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Expected Obj, but got Unknown
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f7: Expected Obj, but got Unknown
		//IL_027b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0286: Expected Obj, but got Unknown
		//IL_01aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b0: Expected Obj, but got Unknown
		//IL_01b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bc: Expected Obj, but got Unknown
		//IL_0304: Unknown result type (might be due to invalid IL or missing references)
		//IL_030e: Expected Obj, but got Unknown
		//IL_0319: Unknown result type (might be due to invalid IL or missing references)
		//IL_032e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0343: Unknown result type (might be due to invalid IL or missing references)
		//IL_028f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0294: Unknown result type (might be due to invalid IL or missing references)
		//IL_029a: Unknown result type (might be due to invalid IL or missing references)
		//IL_029f: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_02aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_0110: Unknown result type (might be due to invalid IL or missing references)
		//IL_0117: Expected Obj, but got Unknown
		//IL_0119: Unknown result type (might be due to invalid IL or missing references)
		//IL_0124: Expected Obj, but got Unknown
		//IL_012d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0133: Unknown result type (might be due to invalid IL or missing references)
		//IL_013d: Expected Obj, but got Unknown
		//IL_013d: Expected Obj, but got Unknown
		//IL_01e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e6: Expected Obj, but got Unknown
		if (_panel != null && _panel.List == list && (Object)_panel.Image != (Object)null && (Object)_panel.Viewport != (Object)null && (Object)_panel.Content != (Object)null)
		{
			return _panel;
		}
		Transform val = list.Find("Image");
		RectTransform val2 = (RectTransform)((val is RectTransform) ? val : null);
		if ((Object)val2 == (Object)null)
		{
			return null;
		}
		RectTransform val3 = null;
		RectTransform val4 = null;
		for (int i = 0; i < _slots.Count; i++)
		{
			if (!((Object)val3 == (Object)null))
			{
				break;
			}
			RectTransform val5 = _slots[i];
			if ((Object)val5 == (Object)null)
			{
				continue;
			}
			Transform parent = ((Transform)val5).parent;
			RectTransform val6 = (RectTransform)((parent is RectTransform) ? parent : null);
			if (!((Object)val6 == (Object)null))
			{
				Transform parent2 = ((Transform)val6).parent;
				RectTransform val7 = (RectTransform)((parent2 is RectTransform) ? parent2 : null);
				if (!((Object)val7 == (Object)null) && !((Object)((Transform)val7).parent != (Object)val2))
				{
					val3 = val7;
					val4 = val6;
				}
			}
		}
		if ((Object)val3 == (Object)null)
		{
			RectTransform val8 = FindPrefix((Transform)val2, "QuickmenuOverride");
			if ((Object)val8 != (Object)null)
			{
				val3 = val8;
				Transform val9 = ((Transform)val8).Find("Holder");
				val4 = (RectTransform)((val9 is RectTransform) ? val9 : null);
				if ((Object)val4 == (Object)null && ((Transform)val8).childCount > 0)
				{
					Transform child = ((Transform)val8).GetChild(0);
					val4 = (RectTransform)((child is RectTransform) ? child : null);
				}
			}
		}
		if ((Object)val3 == (Object)null || (Object)val4 == (Object)null)
		{
			Panel panel = new Panel
			{
				List = list,
				Image = val2
			};
			BindHeader(panel, val2);
			_panel = panel;
			return panel;
		}
		Panel panel2 = new Panel
		{
			List = list,
			Image = val2,
			Viewport = val3,
			Content = val4
		};
		RectMask2D val10 = ((Component)val3).GetComponent<RectMask2D>();
		if ((Object)val10 == (Object)null)
		{
			val10 = ((Component)val3).gameObject.AddComponent<RectMask2D>();
			_maskAdded = true;
		}
		panel2.Mask = val10;
		// 接管底板之前先记原样：LayoutPanel 会改 Image 的锚点/尺寸，切回 Vanilla 要还回去。
		if (!_nativeImageSaved && !((Object)val2 == (Object)null))
		{
			_nativeImage = val2;
			_nativeImageAnchorMin = val2.anchorMin;
			_nativeImageAnchorMax = val2.anchorMax;
			_nativeImagePivot = val2.pivot;
			_nativeImageSizeDelta = val2.sizeDelta;
			_nativeImagePos = val2.anchoredPosition;
			_nativeImageSaved = true;
		}
		if ((Object)_nativeContent == (Object)null)
		{
			_nativeContent = val4;
			_nativeContentAnchorMin = val4.anchorMin;
			_nativeContentAnchorMax = val4.anchorMax;
			_nativeContentPivot = val4.pivot;
			_nativeContentLayout = ((Component)val4).GetComponent<LayoutGroup>();
			_nativeContentLayoutOn = (Object)(object)_nativeContentLayout != (Object)null && ((Behaviour)_nativeContentLayout).enabled;
			_nativeContentFitter = ((Component)val4).GetComponent<ContentSizeFitter>();
			_nativeContentFitterOn = (Object)(object)_nativeContentFitter != (Object)null && ((Behaviour)_nativeContentFitter).enabled;
		}
		DisableLayouts((Transform)val4);
		val4.anchorMin = new Vector2(0f, 1f);
		val4.anchorMax = new Vector2(1f, 1f);
		val4.pivot = new Vector2(0.5f, 1f);
		BindHeader(panel2, val2);
		DetachNativeScroll(panel2);
		EnsureScrollBar(panel2);
		_scrollTarget = _scroll;
		_panel = panel2;
		return panel2;
	}

	private static void BindHeader(Panel p, RectTransform img)
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Expected Obj, but got Unknown
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Expected Obj, but got Unknown
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Expected Obj, but got Unknown
		//IL_006f: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Expected Obj, but got Unknown
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c7: Expected I4, but got Unknown
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Expected I4, but got Unknown
		Transform val = ((Transform)img).Find("Header");
		RectTransform val2 = (RectTransform)((val is RectTransform) ? val : null);
		if (!((Object)val2 == (Object)null))
		{
			p.Header = val2;
			p.HeaderText = ((Component)val2).GetComponent<TMP_Text>();
			if ((Object)p.HeaderText == (Object)null)
			{
				p.HeaderText = ((Component)val2).GetComponentInChildren<TMP_Text>(true);
			}
			if (!_nativeHeaderSaved && !((Object)p.HeaderText == (Object)null))
			{
				_nativeHeader = p.HeaderText;
				_nativeHeaderText = p.HeaderText.text;
				_nativeHeaderSize = p.HeaderText.fontSize;
				_nativeHeaderWrap = p.HeaderText.enableWordWrapping;
				_nativeHeaderAlign = (int)p.HeaderText.alignment;
				_nativeHeaderOverflow = (int)p.HeaderText.overflowMode;
				_nativeHeaderSaved = true;
			}
		}
	}

	private static void DetachNativeScroll(Panel p)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Expected Obj, but got Unknown
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Expected Obj, but got Unknown
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Expected Obj, but got Unknown
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Expected Obj, but got Unknown
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Expected Obj, but got Unknown
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Expected Obj, but got Unknown
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b3: Expected Obj, but got Unknown
		if (p == null || (Object)p.Viewport == (Object)null)
		{
			return;
		}
		Component val = (Component)p.Viewport;
		ScrollRect val2 = val.GetComponent<ScrollRect>();
		if ((Object)val2 == (Object)null)
		{
			val2 = val.GetComponentInParent<ScrollRect>();
		}
		if ((Object)val2 != (Object)null && ((Behaviour)val2).enabled)
		{
			_nativeScrollRect = val2;
			_nativeScrollRectOn = true;
			((Behaviour)val2).enabled = false;
		}
		Transform parent = val.transform.parent;
		if ((Object)parent == (Object)null)
		{
			return;
		}
		Transform val3 = parent.Find("Scrollbar");
		if (!((Object)val3 == (Object)null))
		{
			Scrollbar component = ((Component)val3).GetComponent<Scrollbar>();
			if ((Object)component != (Object)null)
			{
				_nativeScrollbar = component;
				_nativeScrollbarActive = ((Component)val3).gameObject.activeSelf;
				((UnityEventBase)component.onValueChanged).RemoveAllListeners();
			}
			if (((Component)val3).gameObject.activeSelf)
			{
				((Component)val3).gameObject.SetActive(false);
			}
		}
	}

	private static void EnsureScrollBar(Panel p)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Expected Obj, but got Unknown
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Expected Obj, but got Unknown
		//IL_015f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0165: Expected Obj, but got Unknown
		//IL_0166: Unknown result type (might be due to invalid IL or missing references)
		//IL_0171: Expected Obj, but got Unknown
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Expected Obj, but got Unknown
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Expected Obj, but got Unknown
		//IL_01a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c2: Expected Obj, but got Unknown
		//IL_01c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01da: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f6: Unknown result type (might be due to invalid IL or missing references)
		//IL_020b: Unknown result type (might be due to invalid IL or missing references)
		//IL_021f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0229: Unknown result type (might be due to invalid IL or missing references)
		//IL_0238: Unknown result type (might be due to invalid IL or missing references)
		//IL_017b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0186: Expected Obj, but got Unknown
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_007b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Expected Obj, but got Unknown
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0189: Unknown result type (might be due to invalid IL or missing references)
		//IL_0114: Unknown result type (might be due to invalid IL or missing references)
		//IL_011f: Expected Obj, but got Unknown
		//IL_0123: Unknown result type (might be due to invalid IL or missing references)
		if (p == null || (Object)p.Image == (Object)null)
		{
			return;
		}
		Vector2 val5;
		if ((Object)p.ScrollTrack == (Object)null)
		{
			Transform val = ((Transform)p.Image).Find("LethalMenuUIScrollTrack");
			RectTransform val2 = (RectTransform)((val is RectTransform) ? val : null);
			Image val3;
			if ((Object)val2 != (Object)null)
			{
				val3 = ((Component)val2).GetComponent<Image>();
			}
			else
			{
				GameObject val4 = new GameObject("LethalMenuUIScrollTrack");
				val4.transform.SetParent((Transform)p.Image, false);
				val2 = val4.AddComponent<RectTransform>();
				val5 = (val2.anchorMax = new Vector2(1f, 1f));
				Vector2 anchorMin = val5;
				val2.anchorMin = anchorMin;
				val2.pivot = new Vector2(1f, 1f);
				val2.sizeDelta = new Vector2(12f, 140f);
				val2.anchoredPosition = new Vector2(-8f, 4f);
				val3 = val4.AddComponent<Image>();
				((Graphic)val3).raycastTarget = false;
			}
			if ((Object)val3 != (Object)null)
			{
				ApplyRound(val3, BarTrackColor, RoundRadius.Xs);
				p.ScrollTrack = val3;
				((Component)val3).gameObject.SetActive(false);
			}
		}
		Transform val7 = ((Transform)p.Image).Find("LethalMenuUIScrollBar");
		RectTransform val8 = (RectTransform)((val7 is RectTransform) ? val7 : null);
		Image component;
		if ((Object)val8 != (Object)null)
		{
			component = ((Component)val8).GetComponent<Image>();
			if ((Object)component != (Object)null)
			{
				ApplyRound(component, BarColor, RoundRadius.Xs);
				p.ScrollBar = component;
				OrderScrollTrack(p);
				return;
			}
		}
		GameObject val9 = new GameObject("LethalMenuUIScrollBar");
		val9.transform.SetParent((Transform)p.Image, false);
		RectTransform val10 = val9.AddComponent<RectTransform>();
		val5 = (val10.anchorMax = new Vector2(1f, 1f));
		Vector2 anchorMin2 = val5;
		val10.anchorMin = anchorMin2;
		val10.pivot = new Vector2(1f, 1f);
		val10.sizeDelta = new Vector2(8f, 140f);
		val10.anchoredPosition = new Vector2(-10f, 4f);
		component = val9.AddComponent<Image>();
		((Graphic)component).raycastTarget = false;
		ApplyRound(component, BarColor, RoundRadius.Xs);
		p.ScrollBar = component;
		val9.SetActive(false);
		OrderScrollTrack(p);
	}

	private static void OrderScrollTrack(Panel p)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Expected Obj, but got Unknown
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Expected Obj, but got Unknown
		if (p != null && !((Object)p.ScrollTrack == (Object)null) && !((Object)p.ScrollBar == (Object)null))
		{
			Transform transform = ((Component)p.ScrollBar).transform;
			Transform transform2 = ((Component)p.ScrollTrack).transform;
			int siblingIndex = transform.GetSiblingIndex();
			if (transform2.GetSiblingIndex() != siblingIndex - 1)
			{
				transform2.SetSiblingIndex(siblingIndex);
			}
		}
	}

	private static void LayoutPanel(Panel p, RectTransform listRt)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected Obj, but got Unknown
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_010f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0129: Unknown result type (might be due to invalid IL or missing references)
		//IL_0139: Unknown result type (might be due to invalid IL or missing references)
		//IL_0144: Expected Obj, but got Unknown
		//IL_01d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01dc: Expected Obj, but got Unknown
		//IL_0159: Unknown result type (might be due to invalid IL or missing references)
		//IL_0173: Unknown result type (might be due to invalid IL or missing references)
		//IL_018d: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f4: Unknown result type (might be due to invalid IL or missing references)
		//IL_020e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0228: Unknown result type (might be due to invalid IL or missing references)
		//IL_0242: Unknown result type (might be due to invalid IL or missing references)
		if (p == null || (Object)p.Image == (Object)null)
		{
			return;
		}
		Rect rect = listRt.rect;
		float width = rect.width;
		float height = rect.height;
		// 顶部留白从 8 放到 14：原来底板几乎贴着列表区域上沿，
		// 上方标题和场景顶部挤在一起，看着就是"位置偏上"。
		float num = rect.yMax - 14f;
		float num2 = 1004f;
		float num3 = Mathf.Clamp(width - 40f, 320f, num2);
		float num4 = Mathf.Max(150f, height - 150f);
		float num5 = Mathf.Min(364f, num4);
		float num6 = EscUi.MainButtonsTopY();
		if (!float.IsNaN(num6))
		{
			// 和主按钮之间本来只留 10，视觉上底板像压在按钮上；
			// 放到 18 留出呼吸，也让"底板 / 按钮"两层关系更清楚。
			float num7 = num - num6 - 18f;
			if (num7 > 0f && num5 > num7)
			{
				num5 = num7;
			}
		}
		num5 = Mathf.Max(num5, 150f);
		float wantW = num3;
		float wantH = num5;
		if (float.IsNaN(num6) && _capH > 0f && wantH > _capH)
		{
			// 主按钮位置这一刻还拿不到，封顶等于没做：先沿用上次打开时的最终高度，
			// 免得底板先按未封顶的高度撑起来，下一帧又被压回去。
			wantH = _capH;
		}
		// 主按钮那一排还没布局出来、本次打开又没记到过封顶值时，先等一帧不下发几何；
		// 否则底板先按未封顶的高度撑起来，下一帧再压回去，肉眼就是闪一下加回弹。
		// 只等一帧：主按钮一出来就一次求解到位，万一始终拿不到位置也照旧走老逻辑，不会卡住不显示。
		if (!_panelWaited && float.IsNaN(num6) && _capH <= 0f)
		{
			_panelWaited = true;
			return;
		}
		if (!_panelSeen || _imgH <= 0f)
		{
			_imgW = wantW;
			_imgH = wantH;
			_panelSeen = true;
		}
		else
		{
			float num8 = Mathf.Abs(wantH - _imgH);
			float num9b = Mathf.Abs(wantW - _imgW);
			if (num8 > 0.5f)
			{
				// 高度限速跟随：把"某一帧的大跳"摊成几帧的收拢，肉眼看不到回弹。
				_imgH = Mathf.MoveTowards(_imgH, wantH, Mathf.Max(240f, num8 * 14f) * Time.unscaledDeltaTime);
			}
			if (num9b > 0.5f)
			{
				_imgW = Mathf.MoveTowards(_imgW, wantW, Mathf.Max(480f, num9b * 14f) * Time.unscaledDeltaTime);
			}
		}
		if (!float.IsNaN(num6))
		{
			_capH = _imgH;
		}
		SetAnchorIfChanged(p.Image, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
		SetSizeIfChanged(p.Image, _imgW, _imgH);
		SetPosIfChanged(p.Image, 0f, -14f);
		if ((Object)p.Header != (Object)null)
		{
			SetAnchorIfChanged(p.Header, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
			SetSizeIfChanged(p.Header, -36f, 28f);
			SetPosIfChanged(p.Header, 18f, -5f);
		}
		if ((Object)p.Viewport != (Object)null)
		{
			// 原来这四行每帧无条件写。RectTransform 只要被 set 一次就会把整块 Canvas 标脏，
			// 视口一脏，里面的卡片和滑条就要跟着重算 —— 这是"明明没动却在抖"的隐藏来源之一。
			SetAnchorIfChanged(p.Viewport, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
			Vector2 wantOffsetMin = new Vector2(6f, 6f);
			Vector2 wantOffsetMax = new Vector2(-6f, -36f);
			if (p.Viewport.offsetMin != wantOffsetMin)
			{
				p.Viewport.offsetMin = wantOffsetMin;
			}
			if (p.Viewport.offsetMax != wantOffsetMax)
			{
				p.Viewport.offsetMax = wantOffsetMax;
			}
		}
		EnsureHeadLine(p);
	}

	private static void EnsureHeadLine(Panel p)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Expected Obj, but got Unknown
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Expected Obj, but got Unknown
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Expected Obj, but got Unknown
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Expected Obj, but got Unknown
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		if (p != null && !((Object)p.Image == (Object)null))
		{
			Transform val = ((Transform)p.Image).Find("LethalMenuUIHeadLine");
			RectTransform val2 = (RectTransform)((val is RectTransform) ? val : null);
			if ((Object)val2 == (Object)null)
			{
				GameObject val3 = new GameObject("LethalMenuUIHeadLine");
				val3.transform.SetParent((Transform)p.Image, false);
				val2 = val3.AddComponent<RectTransform>();
				Image val4 = val3.AddComponent<Image>();
				((Graphic)val4).color = HeadLineColor;
				((Graphic)val4).raycastTarget = false;
				((Transform)val2).SetAsLastSibling();
			}
			// 分隔线同样是每次 Tick 都写一遍，同值写入也照样把 Canvas 标脏。
			SetAnchorIfChanged(val2, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
			SetSizeIfChanged(val2, -36f, 1.5f);
			SetPosIfChanged(val2, 0f, -34.5f);
		}
	}

	private static void LayoutCards(Panel p, float listW, float listH)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Expected Obj, but got Unknown
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Expected Obj, but got Unknown
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_011f: Unknown result type (might be due to invalid IL or missing references)
		//IL_012a: Expected Obj, but got Unknown
		//IL_0132: Unknown result type (might be due to invalid IL or missing references)
		//IL_0174: Unknown result type (might be due to invalid IL or missing references)
		//IL_0151: Unknown result type (might be due to invalid IL or missing references)
		//IL_0211: Unknown result type (might be due to invalid IL or missing references)
		//IL_0216: Unknown result type (might be due to invalid IL or missing references)
		//IL_021d: Unknown result type (might be due to invalid IL or missing references)
		//IL_021f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0222: Unknown result type (might be due to invalid IL or missing references)
		//IL_0234: Unknown result type (might be due to invalid IL or missing references)
		//IL_0243: Unknown result type (might be due to invalid IL or missing references)
		//IL_0251: Unknown result type (might be due to invalid IL or missing references)
		//IL_0287: Unknown result type (might be due to invalid IL or missing references)
		//IL_029f: Unknown result type (might be due to invalid IL or missing references)
		float num = (((Object)p.Image != (Object)null) ? p.Image.sizeDelta.x : listW);
		float num2 = (((Object)p.Image != (Object)null) ? p.Image.sizeDelta.y : listH);
		float num3 = num - 12f;
		float num4 = num2 - 36f - 6f;
		if (!(num3 < 40f) && !(num4 < 40f))
		{
			int num5 = 3;
			while (num5 > 1 && (num3 - (float)(num5 - 1) * 16f) / (float)num5 < 150f)
			{
				num5--;
			}
			int count = _live.Count;
			if (count > 0 && count < num5)
			{
				num5 = count;
			}
			int num6 = ((count <= 0) ? 1 : Mathf.CeilToInt((float)count / (float)num5));
			float num7 = (num3 - (float)(num5 - 1) * 16f) / (float)num5;
			if (num7 > 320f)
			{
				num7 = 320f;
			}
			float num8 = 150f;
			if (num6 <= 1 && num8 > num4)
			{
				num8 = num4;
			}
			float num9 = (float)num6 * num8 + (float)(num6 - 1) * 18f;
			if (num9 < num4)
			{
				num9 = num4;
			}
			if ((Object)p.Content != (Object)null && (Mathf.Abs(p.Content.sizeDelta.y - num9) > 0.5f || !Mathf.Approximately(p.Content.sizeDelta.x, 0f)))
			{
				p.Content.sizeDelta = new Vector2(0f, num9);
			}
			float num10 = (float)num5 * num7 + (float)(num5 - 1) * 16f;
			float num11 = num7 + 16f;
			float num12 = num8 + 18f;
			for (int i = 0; i < count; i++)
			{
				int num13 = i % num5;
				int num14 = i / num5;
				float num15 = (0f - num10) * 0.5f + num7 * 0.5f + (float)num13 * num11;
				float num16 = 0f - (num8 * 0.5f + (float)num14 * num12);
				Card card = _live[i];
				RectTransform slot = card.Slot;
				// 卡片位置每帧都算一遍，但只有真的变了才写回 RectTransform：
				// 无条件赋值会把 Canvas 一直标脏，滚动和打开菜单时就看着"抖"。
				SetAnchorIfChanged(slot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f));
				SetSizeIfChanged(slot, num7, num8);
				SetPosIfChanged(slot, num15, num16);
				// 先摘掉原版那条拉条容器，再按卡片布局摆放滑条。
				AdaptSlider(card);
				// 音量条必须在 LayoutCard 之前建好：LayoutCard 要按"控件是否存在"决定滑条留多宽。
				EnsureVolumeControl(card);
				LayoutCard(card, num7, num8);
				DressSlider(card);
				// 名字背景每帧抹一次：原版这块按钮底会在列表刷新时被自己刷回来，
				// 只在新建成时抹一次，换个人进房就又冒出来了。
				DressNameBg(card);
				// 头像框也每帧校一次方形：这样连"上一版已经建好、带着圆角 sprite"的老 frame
				// 也能就地纠正，不用等卡片重建。
				// 底板底色按悬停态平滑过渡，每拍刷新才能跟手。
				TintCardBg(card);
				EnsureRing(card.AvatarFrame);
				PaintName(card.NameTmp);
				PaintButton(card.Profile, card.ProfileLabel, BtnBlue);
				PaintButton(card.Kick, card.KickLabel, BtnRed);
				PaintMute(card);
				// 显示层：当前百分比 / 编辑态字符 / 静音降亮，都在这刷。
				PaintVolume(card);
				// 原版玩家列表没有任何自标记，这条竖线最不原版，先关掉。
				// PaintSelfMark(card);
			}
			ApplyScroll(p);
		}
	}

	private static void LayoutCard(Card c, float cw, float ch)
	{
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cf: Expected Obj, but got Unknown
		//IL_0137: Unknown result type (might be due to invalid IL or missing references)
		//IL_0142: Expected Obj, but got Unknown
		//IL_00d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0103: Unknown result type (might be due to invalid IL or missing references)
		//IL_010d: Unknown result type (might be due to invalid IL or missing references)
		//IL_015f: Unknown result type (might be due to invalid IL or missing references)
		//IL_016a: Expected Obj, but got Unknown
		//IL_018a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0195: Expected Obj, but got Unknown
		//IL_01db: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e6: Expected Obj, but got Unknown
		//IL_019d: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a8: Expected Obj, but got Unknown
		//IL_0249: Unknown result type (might be due to invalid IL or missing references)
		//IL_0254: Expected Obj, but got Unknown
		//IL_020d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0218: Expected Obj, but got Unknown
		//IL_0365: Unknown result type (might be due to invalid IL or missing references)
		//IL_0370: Expected Obj, but got Unknown
		//IL_03b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_03bf: Expected Obj, but got Unknown
		//IL_01cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d5: Expected Obj, but got Unknown
		//IL_03ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_03d9: Expected Obj, but got Unknown
		//IL_03dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e8: Expected Obj, but got Unknown
		//IL_03ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0401: Expected Obj, but got Unknown
		//IL_0401: Expected Obj, but got Unknown
		//IL_0405: Unknown result type (might be due to invalid IL or missing references)
		//IL_041b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0427: Unknown result type (might be due to invalid IL or missing references)
		//IL_0433: Unknown result type (might be due to invalid IL or missing references)
		//IL_045d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0464: Expected Obj, but got Unknown
		//IL_0466: Unknown result type (might be due to invalid IL or missing references)
		//IL_0471: Expected Obj, but got Unknown
		//IL_0481: Unknown result type (might be due to invalid IL or missing references)
		//IL_0486: Unknown result type (might be due to invalid IL or missing references)
		//IL_048d: Unknown result type (might be due to invalid IL or missing references)
		//IL_048f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0493: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ce: Unknown result type (might be due to invalid IL or missing references)
		float num = 12f;
		float num2 = Mathf.Clamp(ch * 0.067f, 8f, 14f);
		float num3 = Mathf.Clamp(ch * 0.18f, 22f, 32f);
		float num4 = Mathf.Clamp(ch * 0.11f, 12f, 20f);
		float num5 = ch - num * 2f - num3 - num4 - num2 * 2f;
		num5 = Mathf.Clamp(num5, 40f, Mathf.Max(40f, ch * 0.52f));
		float num6 = ch * 0.5f - num;
		float y = num6 - num5 * 0.5f;
		float num7 = num6 - num5 - num2 - num3 * 0.5f;
		float y2 = (0f - ch) * 0.5f + num + num4 * 0.5f;
		if ((Object)c.Bg != (Object)null)
		{
			RectTransform bg = c.Bg;
			bg.anchorMin = Vector2.zero;
			bg.anchorMax = Vector2.one;
			bg.pivot = new Vector2(0.5f, 0.5f);
			bg.offsetMin = Vector2.zero;
			bg.offsetMax = Vector2.zero;
		}
		float x = (0f - cw) * 0.5f + num + num5 * 0.5f;
		if ((Object)c.AvatarFrame != (Object)null)
		{
			SetPosSoft(c.AvatarFrame, x, y, num5, num5);
		}
		else if ((Object)c.Avatar != (Object)null)
		{
			SetPosSoft(((Graphic)c.Avatar).rectTransform, x, y, num5, num5);
		}
		if ((Object)c.Ring == (Object)null && (Object)c.Slot != (Object)null)
		{
			Transform val = ((Transform)c.Slot).Find("LethalMenuUIRing");
			c.Ring = (RectTransform)((val is RectTransform) ? val : null);
		}
		if ((Object)c.Ring != (Object)null)
		{
			SetPosSoft(c.Ring, x, y, num5 + 6f, num5 + 6f);
			if ((Object)c.AvatarFrame != (Object)null)
			{
				int siblingIndex = ((Transform)c.Ring).GetSiblingIndex();
				int siblingIndex2 = ((Transform)c.AvatarFrame).GetSiblingIndex();
				if (siblingIndex > siblingIndex2)
				{
					((Transform)c.Ring).SetSiblingIndex(siblingIndex2);
				}
			}
		}
		if ((Object)c.Name != (Object)null)
		{
			float num8 = (0f - cw) * 0.5f + num + num5 + num2 + 4f;
			float num9 = cw * 0.5f - num - 4f;
			float num10 = Mathf.Max(40f, num9 - num8);
			float h = Mathf.Clamp(num5 * 0.5f, 20f, 36f);
			// 名字上移到头像方块的上边线：头像 Rect 中心是 y、边长 num5，
			// 顶边落在 y + num5*0.5；名字框中心 = 顶边 - 半个框高，框顶就正好压在那条线上。
			float y3 = y + num5 * 0.5f - h * 0.5f;
			SetPosSoft(c.Name, num8 + num10 * 0.5f, y3, num10, h);
		}
		float num11 = cw - num * 2f;
		float num12 = 6f;
		float num13 = Mathf.Max(36f, (num11 - num12 * 2f) / 3f);
		float num14 = (0f - num11) * 0.5f + num13 * 0.5f;
		SetPosSoft(c.Profile, num14, num7, num13, num3);
		SetPosSoft(c.Mute, num14 + num13 + num12, num7, num13, num3);
		SetPosSoft(c.Kick, num14 + (num13 + num12) * 2f, num7, num13, num3);
		EnsureCardLine(c);
		if ((Object)c.Line != (Object)null)
		{
			SetPosSoft(c.Line, 0f, num7 + num3 * 0.5f + 5f, num11, 1.2f);
		}
		// 音量行交给控制条统一摆：有 [麦克风][滑条][百分比][√] 时滑条要让出右边那两块的位置，
		// 控件还没建起来（首帧 / 切主题）时它内部会退回"滑条铺满"的老样子。
		LayoutVolumeRow(c, num11, y2, num4);
		if ((Object)c.Slider != (Object)null)
		{
			// 滑条内部件同样改成「变了才写」：RectTransform 每次 set 都会把 Canvas 标脏，
			// 而这里每帧都在跑。标脏一次，滑条的 Fill/Handle 就要重算一次矩形 ——
			// 卡在拖动中的那一瞬间看，就是滑块跟着手抖。
			RectTransform val2 = FindPrefix((Transform)c.Slider, "Slider");
			if ((Object)val2 != (Object)null && (Object)val2 != (Object)c.Slider)
			{
				Vector2 wantMin = Vector2.zero;
				Vector2 wantMax = new Vector2(0.86f, 1f);
				if (val2.anchorMin != wantMin)
				{
					val2.anchorMin = wantMin;
				}
				if (val2.anchorMax != wantMax)
				{
					val2.anchorMax = wantMax;
				}
				if (val2.offsetMin != Vector2.zero)
				{
					val2.offsetMin = Vector2.zero;
				}
				if (val2.offsetMax != Vector2.zero)
				{
					val2.offsetMax = Vector2.zero;
				}
			}
			Transform val3 = ((Transform)c.Slider).Find("Image");
			RectTransform val4 = (RectTransform)((val3 is RectTransform) ? val3 : null);
			if ((Object)val4 != (Object)null)
			{
				Vector2 wantAnchor = new Vector2(1f, 0.5f);
				if (val4.anchorMin != wantAnchor)
				{
					val4.anchorMin = wantAnchor;
				}
				if (val4.anchorMax != wantAnchor)
				{
					val4.anchorMax = wantAnchor;
				}
				if (val4.pivot != wantAnchor)
				{
					val4.pivot = wantAnchor;
				}
				Vector2 wantSize = new Vector2(16f, num4);
				if (val4.sizeDelta != wantSize)
				{
					val4.sizeDelta = wantSize;
				}
				Vector2 wantPos = new Vector2(-2f, 0f);
				if (val4.anchoredPosition != wantPos)
				{
					val4.anchoredPosition = wantPos;
				}
			}
		}
	}

	private static void UpdateHeader(Panel p)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected Obj, but got Unknown
		if (p != null && !((Object)p.HeaderText == (Object)null))
		{
			string text = RoomName();
			string text2 = (string.IsNullOrEmpty(text) ? "Crew:" : ("Crew: " + text));
			if (p.HeaderText.text != text2)
			{
				p.HeaderText.text = text2;
			}
			if (p.HeaderText.fontSize < 22f)
			{
				p.HeaderText.fontSize = 26f;
			}
			p.HeaderText.alignment = (TextAlignmentOptions)513;
			p.HeaderText.enableWordWrapping = false;
			p.HeaderText.overflowMode = (TextOverflowModes)1;
		}
	}

	private static string RoomName()
	{
		if (Time.unscaledTime < _nextRoom)
		{
			return _room;
		}
		_nextRoom = Time.unscaledTime + 1.5f;
		_room = ReadRoomName();
		return _room;
	}

	private static string ReadRoomName()
	{
		try
		{
			if (!_roomResolved)
			{
				_roomResolved = true;
				_gnmType = FindType("GameNetworkManager");
				if (_gnmType != null)
				{
					_gnmInstance = _gnmType.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
					_lobbyProp = _gnmType.GetProperty("currentLobby", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					_lobbyNameField = _gnmType.GetField("steamLobbyName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				}
			}
			if (_gnmType == null || _gnmInstance == null)
			{
				return "";
			}
			object value = _gnmInstance.GetValue(null, null);
			if (value == null)
			{
				return "";
			}
			string text = null;
			if (_lobbyProp != null)
			{
				object value2 = _lobbyProp.GetValue(value, null);
				if (value2 != null)
				{
					if (_lobbyGetData == null)
					{
						_lobbyGetData = value2.GetType().GetMethod("GetData", new Type[1] { typeof(string) });
					}
					if (_lobbyGetData != null)
					{
						try
						{
							text = _lobbyGetData.Invoke(value2, new object[1] { "name" }) as string;
						}
						catch
						{
							text = null;
						}
					}
				}
			}
			if (string.IsNullOrEmpty(text) && _lobbyNameField != null)
			{
				try
				{
					text = _lobbyNameField.GetValue(value) as string;
				}
				catch
				{
					text = null;
				}
			}
			if (string.IsNullOrEmpty(text))
			{
				return "";
			}
			return text.Replace("\n", " ").Trim();
		}
		catch
		{
			return "";
		}
	}

	private static Type FindType(string name)
	{
		Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
		for (int i = 0; i < assemblies.Length; i++)
		{
			try
			{
				Type type = assemblies[i].GetType(name, throwOnError: false);
				if (type != null)
				{
					return type;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static void CollectSlots(Transform t, int depth)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Expected Obj, but got Unknown
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Expected Obj, but got Unknown
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Expected Obj, but got Unknown
		if ((Object)t == (Object)null || depth > 4)
		{
			return;
		}
		for (int i = 0; i < t.childCount; i++)
		{
			Transform child = t.GetChild(i);
			if ((Object)child == (Object)null)
			{
				continue;
			}
			if (((Object)child).name.StartsWith("PlayerListSlot", StringComparison.Ordinal))
			{
				RectTransform val = (RectTransform)((child is RectTransform) ? child : null);
				if ((Object)val != (Object)null)
				{
					_slots.Add(val);
				}
			}
			else
			{
				CollectSlots(child, depth + 1);
			}
		}
	}

	private static Card EnsureCard(RectTransform slot)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ae: Expected Obj, but got Unknown
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c0: Expected Obj, but got Unknown
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d2: Expected Obj, but got Unknown
		//IL_00d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e4: Expected Obj, but got Unknown
		//IL_0126: Unknown result type (might be due to invalid IL or missing references)
		//IL_0131: Expected Obj, but got Unknown
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_006a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Expected Obj, but got Unknown
		//IL_0074: Expected Obj, but got Unknown
		//IL_014b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0156: Expected Obj, but got Unknown
		//IL_0170: Unknown result type (might be due to invalid IL or missing references)
		//IL_017b: Expected Obj, but got Unknown
		//IL_018e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0198: Expected Obj, but got Unknown
		//IL_01a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ae: Expected Obj, but got Unknown
		//IL_01bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c5: Expected Obj, but got Unknown
		//IL_01d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01dc: Expected Obj, but got Unknown
		//IL_0204: Unknown result type (might be due to invalid IL or missing references)
		//IL_020f: Expected Obj, but got Unknown
		//IL_028e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0299: Expected Obj, but got Unknown
		//IL_02b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bf: Expected Obj, but got Unknown
		//IL_02da: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e5: Expected Obj, but got Unknown
		//IL_0301: Unknown result type (might be due to invalid IL or missing references)
		//IL_030c: Expected Obj, but got Unknown
		//IL_0329: Unknown result type (might be due to invalid IL or missing references)
		//IL_0334: Expected Obj, but got Unknown
		if ((Object)slot == (Object)null)
		{
			return null;
		}
		int instanceID = ((Object)slot).GetInstanceID();
		if (_cards.TryGetValue(instanceID, out var value) && (Object)value.Slot == (Object)slot)
		{
			EnsureAvatar(value);
			EnsureMute(value);
			SyncAvatar(value);
			KeepSliderVisible(value);
			return value;
		}
		RectTransform name2 = FindDeep((Transform)slot, "PlayerNameButton");
		RectTransform val = FindDeep((Transform)slot, "ProfileIcon");
		RectTransform kick = FindDeep((Transform)slot, "KickButton");
		RectTransform val2 = FindDeep((Transform)slot, "VoiceVolumeSlider");
		value = new Card();
		value.Slot = slot;
		value.Name = name2;
		value.Profile = val;
		value.Kick = kick;
		value.Slider = val2;
		value.ProfileImg = (((Object)val != (Object)null) ? ((Component)val).GetComponent<Image>() : null);
		value.ProfileSprite = (((Object)value.ProfileImg != (Object)null) ? value.ProfileImg.sprite : null);
		value.SliderComp = (((Object)val2 != (Object)null) ? ((Component)val2).GetComponentInChildren<Slider>(true) : null);
		TMP_Text val3 = FindDeepText((Transform)slot);
		value.NameTmp = (((Object)value.Name != (Object)null) ? FindDeepText((Transform)value.Name) : val3);
		if ((Object)value.Profile != (Object)null)
		{
			value.ProfileLabel = EnsureLabel(value.Profile, "LethalMenuUIProfileLabel", "PROFILE", val3);
		}
		if ((Object)value.Kick != (Object)null)
		{
			value.KickLabel = EnsureLabel(value.Kick, "LethalMenuUIKickLabel", "KICK", val3);
		}
		EnsureBg(value);
		EnsureAvatar(value);
		EnsureMute(value);
		SyncAvatar(value);
		KeepSliderVisible(value);
		_cards[instanceID] = value;
		LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] 船员卡片: " + ((Object)slot).name + " 名条=" + ((Object)value.Name != (Object)null) + " 资料=" + ((Object)value.Profile != (Object)null) + " 踢出=" + ((Object)value.Kick != (Object)null) + " 静音=" + ((Object)value.Mute != (Object)null) + " 滑条=" + ((Object)value.SliderComp != (Object)null)));
		return value;
	}

	private static void EnsureBg(Card card)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected Obj, but got Unknown
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Expected Obj, but got Unknown
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Expected Obj, but got Unknown
		//IL_004f: Expected Obj, but got Unknown
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Expected Obj, but got Unknown
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Expected Obj, but got Unknown
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Expected Obj, but got Unknown
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0108: Unknown result type (might be due to invalid IL or missing references)
		//IL_0123: Unknown result type (might be due to invalid IL or missing references)
		//IL_0137: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		// 0.0.2：卡片底板每次 Tick 都按主题重刷（旧版只在缺失时创建一次，热切主题 / Minimal 都不会更新）；
		// 同时不再给底板挂 Outline —— 实机上 Unity Outline 作用在九宫格圆角底图上会把整张卡片
		// 渲染成描边色的半透明色块（卡片变棕橙色），卡片视觉改由底板本身承担。
		if (card == null || (Object)card.Slot == (Object)null)
		{
			return;
		}

		RectTransform bg = card.Bg;
		if ((Object)bg == (Object)null || !((Object)((Component)bg).transform.parent == (Object)card.Slot))
		{
			Transform found = ((Transform)card.Slot).Find("LethalMenuUICardBg");
			bg = found as RectTransform;
			if ((Object)bg == (Object)null)
			{
				GameObject go = new GameObject("LethalMenuUICardBg");
				go.transform.SetParent((Transform)card.Slot, false);
				bg = go.AddComponent<RectTransform>();
				bg.anchorMin = Vector2.zero;
				bg.anchorMax = Vector2.one;
				bg.offsetMin = Vector2.zero;
				bg.offsetMax = Vector2.zero;
				Image img0 = go.AddComponent<Image>();
				((Graphic)img0).raycastTarget = false;
				go.transform.SetAsFirstSibling();
			}

			card.Bg = bg;
		}

		Image img = ((Component)bg).GetComponent<Image>();
		if ((Object)img != (Object)null)
		{
			ApplyRound(img, CardBg, RoundRadius.Lg);
		}

		Outline outline = ((Component)bg).GetComponent<Outline>();
		if ((Object)outline != (Object)null)
		{
			Object.Destroy((Object)outline);
		}
	}

	internal static Sprite RoundSprite()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Expected Obj, but got Unknown
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected Obj, but got Unknown
		//IL_0142: Unknown result type (might be due to invalid IL or missing references)
		//IL_0151: Unknown result type (might be due to invalid IL or missing references)
		//IL_0171: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0103: Unknown result type (might be due to invalid IL or missing references)
		// 全模组统一由 ThemeUi 提供同一张 32×32、圆角 6px 的九宫格贴图。
		return ThemeUi.RoundSprite();
	}

	// 分级圆角入口：不写档位的老调用统一按 Md 处理，保持既有观感。
	internal static Sprite RoundSprite(RoundRadius level)
	{
		return ThemeUi.RoundSprite(level);
	}

	// 兼容旧调用：不写档位就按 Md 处理。
	private static void ApplyRound(Image img, Color color, bool keepType = false)
	{
		ApplyRound(img, color, RoundRadius.Md, keepType);
	}

	// 分级圆角：控件按语义挑半径（Xs 细条 / Sm 小块 / Md 常规 / Lg 卡片），不再全模组共用一张圆角贴图。
	private static void ApplyRound(Image img, Color color, RoundRadius level, bool keepType = false)
	{
		if ((Object)img == (Object)null)
		{
			return;
		}
		Sprite val = RoundSprite(level);
		if ((Object)img.sprite != (Object)val)
		{
			img.sprite = val;
		}
		// keepType：只换皮不动类型。滑条填充/拖块原版用的是 Image.Type.Filled，
		// 一旦被改成 Sliced，fillAmount 就不再生效，视觉上就"滑条永远不会动"。
		if (!keepType || img.type != UnityEngine.UI.Image.Type.Filled)
		{
			img.type = UnityEngine.UI.Image.Type.Sliced;
		}
		if (((Graphic)img).color != color)
		{
			((Graphic)img).color = color;
		}
	}

	// 去圆角：把 Image 还原成"没有 sprite 的纯色矩形"，类型也从 Sliced 拉回 Simple。
	// 只改 color 不改 sprite 是没用的 —— 圆角是 sprite 的九宫格边框画出来的，
	// 留着它就算换成别的颜色，四个角照样是圆的。
	private static void SetSquare(Image img, Color color)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		if (!((Object)img == (Object)null))
		{
			if ((Object)img.sprite != (Object)null)
			{
				img.sprite = null;
			}
			if (img.type != UnityEngine.UI.Image.Type.Simple)
			{
				img.type = UnityEngine.UI.Image.Type.Simple;
			}
			if (((Graphic)img).color != color)
			{
				((Graphic)img).color = color;
			}
		}
	}

	// 名字不要背景：原版 PlayerNameButton 自带一块九宫格底图，就是截图里名字后面那坨深色长方形。
	// 这里把它以及它下面可能挂的装饰图统一抹成全透明；raycastTarget 不动，点名字该有的交互还在。
	// 注意别顺手把 TMP 文本也当成图形处理 —— TMP_Text 不是 Image，这里天然不会碰到它。
	private static void DressNameBg(Card card)
	{
		if (card == null || (Object)card.Name == (Object)null)
		{
			return;
		}
		Image[] images = ((Component)card.Name).GetComponentsInChildren<Image>(true);
		if (images == null)
		{
			return;
		}
		for (int i = 0; i < images.Length; i++)
		{
			Image img = images[i];
			if ((Object)img == (Object)null)
			{
				continue;
			}
			Color color = ((Graphic)img).color;
			if (color.a != 0f)
			{
				((Graphic)img).color = ThemeUi.WithAlpha(color, 0f);
			}
		}
	}

	// ================= 语音音量：让底部滑条和 MUTE 真的生效 =================
	// 本轮修正（上一版是错的，结论写清楚，免得以后再踩）：
	//   SoundManager.SetPlayerVoiceFilters 里写的是
	//       diageticMixer.SetFloat("PlayerVolume{i}", 16f * playerVoiceVolumes[i]);
	//   而 -70f 是游戏自己的"静音魔法值"（原版 QuickMenuManager.Update 里 num == -1f 才写它）。
	//   上一版把滑条比例先算成 dB、再除以 16，写进 playerVoiceVolumes 的是【负数】。
	//   只要这条链路是按音量比解释的，负数就会被 clamp 成 0 —— 于是"点一个人的 MUTE，
	//   所有人都没声"。这就是第一次改错的根因。
	// 现在的写法是「原样写比例」，一个字都不缩放：
	//   比例 1.00 → 1.00 → 16 * 1.00 = 16 dB   满音量（与原版一致）
	//   比例 0.50 → 0.50 → 16 * 0.50 = 8 dB    半音量（与原版一致）
	//   比例 ~0    → -70  → 16 * -70 ≈ -1120 dB 静音（游戏自己的哨兵值）
	// 之前那版「比例 / 16」等于把所有语音再压低 24dB，满格也只剩 1dB，听感就是"默认静音"。
	private const float VoiceMuteValue = -70f;

	// 仅用于文档/日志换算展示，音量写入不再除以它（见 VoiceGain 注释）。
	private const float VoiceMinRatio = 0.03f;

	// 静音状态按"玩家槽位"记账，不挂在卡片对象上：卡片会随玩家列表重建而销毁，
	// 挂在卡片上就会出现"静音一下又自己恢复"的问题。
	private const int VoiceSlotMax = 8;

	private static readonly bool[] _voiceMuted = new bool[8];

	private static readonly float[] _voiceAnchor = new float[8];

	private static readonly float[] _voiceSaved = new float[8];

	// 每槽位的"用户设定音量等级"（0..1）。音量输出一律从它取值，不再每帧拿滑条现值当输出源：
	// 原版 QuickMenuManager.Update 和 MoreCompany 都会往滑条里回写数值，滑条一旦被写成 0，
	// 旧实现就一直按 0 输出 -70，表现就是"刚调完音量又静音了"。等级只由用户拖动来改。
	private static readonly float[] _voiceLevel = new float[8];

	private static readonly bool[] _voiceLevelKnown = new bool[8];

	// 这一槽位的滑条有没有被玩家亲手拖过。
	// 只有拖过的槽位才允许"把滑条拨回等级"（见 AlignSliderToLevel）：
	// 没拖过就动手 = 一进房间满格滑条自己从 0 跳到 50%，那也是一种回弹。
	private static readonly bool[] _voiceTouched = new bool[8];

	private static QuickMenuManager _quickMenu;

	internal static bool IsMuted(int index)
	{
		return index >= 0 && index < VoiceSlotMax && _voiceMuted[index];
	}

	private static QuickMenuManager QuickMenu()
	{
		if ((Object)_quickMenu == (Object)null)
		{
			_quickMenu = Object.FindObjectOfType<QuickMenuManager>();
		}
		return _quickMenu;
	}

	private static PlayerListSlot[] VoiceSlots()
	{
		QuickMenuManager quickMenuManager = QuickMenu();
		if ((Object)quickMenuManager == (Object)null)
		{
			return null;
		}
		return quickMenuManager.playerListSlots;
	}

	// 这张卡到底是第几个玩家槽位：优先用"滑条引用"反查（每张卡用的就是原版那个滑条对象），
	// 其次用 slotContainer 层级反查，最后才回退到名字尾号。
	// 名字尾号一旦被我们重排/克隆就会和真实索引错位，从而"静音 A 结果静音了 B"。
	internal static int SlotIndexOf(RectTransform slot, Slider slider)
	{
		try
		{
			PlayerListSlot[] array = VoiceSlots();
			if (array != null)
			{
				if ((Object)slider != (Object)null)
				{
					for (int i = 0; i < array.Length; i++)
					{
						if (array[i] != null && (Object)array[i].volumeSlider == (Object)slider)
						{
							return i;
						}
					}
				}
				if ((Object)slot != (Object)null)
				{
					for (int j = 0; j < array.Length; j++)
					{
						if (array[j] == null || (Object)array[j].slotContainer == (Object)null)
						{
							continue;
						}
						Transform val = array[j].slotContainer.transform;
						if ((Object)val == (Object)slot || ((Transform)slot).IsChildOf(val))
						{
							return j;
						}
					}
				}
			}
		}
		catch
		{
		}
		return SlotIndex(slot);
	}

	/// <summary>
	/// 这根滑条此刻是不是正被玩家按住拖。
	/// Unity 把拖动状态挂在 PointerInputModule 上，但那套 API 是 protected，
	/// 外部读不到（编译期就过不去）。这里用等价判定：
	/// 鼠标左键按着 + 指针落在滑条矩形内 ⇒ 玩家正在拖这根滑条
	/// （Slider 只会在按下点确实落在自己身上时才进入拖动）。
	/// </summary>
	private static bool IsDragging(Slider slider)
	{
		if ((Object)slider == (Object)null)
		{
			return false;
		}
		if (!Input.GetMouseButton(0))
		{
			return false;
		}
		RectTransform rt = ((Component)slider).transform as RectTransform;
		if ((Object)rt == (Object)null)
		{
			return false;
		}
		return RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition, CanvasCam(rt));
	}

	/// <summary>
	/// 松手后把滑条显示对齐到玩家设定的等级。
	/// 原版 QuickMenuManager.Update 和 MoreCompany 都会往 volumeSlider.value 回写数值，
	/// 回写到旧值 / 0 时滑条看着就被"弹回去"了，而实际音量还是我们记的等级 —— 于是
	/// 滑块位置和听感对不上。这里每帧静默比对一次，偏差超过半个百分点才用
	/// SetValueWithoutNotify 拨回来（不触发 onValueChanged，不会和拖动打架）。
	/// 只在"玩家亲手拖过"的槽位生效，避免一进房间滑条自己从 0 跳到 50%。
	/// </summary>
	internal static void AlignSliderToLevel(int index, Slider slider)
	{
		if ((Object)slider == (Object)null || index < 0 || index >= VoiceSlotMax)
		{
			return;
		}
		if (!_voiceLevelKnown[index] || !_voiceTouched[index] || _voiceMuted[index])
		{
			return;
		}
		if (IsDragging(slider))
		{
			return;
		}
		float max = (slider.maxValue > 0.0001f) ? slider.maxValue : 1f;
		float want = Mathf.Clamp01(_voiceLevel[index]) * max;
		float tol = Mathf.Max(0.0005f, max * 0.005f);
		if (Mathf.Abs(slider.value - want) > tol)
		{
			slider.SetValueWithoutNotify(want);
		}
	}

	// 唯一的音量换算入口：静音一律 -70，其余一律写 0..1 的原始比例。
	// 注意：playerVoiceVolumes[i] 的语义就是「音量比例」，放大成 dB 是 SoundManager.SetPlayerVoiceFilters
	// 里 x16 那一步的事。这里若再除以 16，等于把每一位玩家的语音电平再压低 16 倍（-24dB），
	// 满格滑条也只有 1dB —— 玩家听到的后果就是「默认静音/几乎没有声音」。
	internal static float VoiceGain(int index, Slider slider)
	{
		if (index < 0 || index >= VoiceSlotMax)
		{
			return VoiceRatioOf(slider);
		}
		float num = VoiceRatioOf(slider);
		// 正按着拖的时候，滑条就是唯一权威，连 0 也算数（拖到最左就是"这个人没声"）。
		// 这一条不能省：原版 / MoreCompany 回写旧值时，滑条值明明变了，下面
		// "只认非 0 变化"的兜底会把变化吃掉，表现成"调完音量又弹回原来的位置"。
		if (IsDragging(slider))
		{
			_voiceLevel[index] = num;
			_voiceLevelKnown[index] = true;
			_voiceTouched[index] = true;
			if (_voiceMuted[index])
			{
				_voiceMuted[index] = false;
			}
			return num;
		}
		if (!_voiceLevelKnown[index])
		{
			// 第一次见到这个槽位（刚进大厅 / 刚重连）：拿滑条现值当初值。
			// 滑条还没初始化（value 为 0）时按原版 playerVoiceVolumes 的默认值 0.5 起步，
			// 否则一进房间就是"谁都听不见"。
			_voiceLevel[index] = ((num > 0.0001f) ? num : 0.5f);
			_voiceLevelKnown[index] = true;
		}
		else if (num > 0.0001f && Mathf.Abs(num - _voiceLevel[index]) > 0.0001f)
		{
			// 兜底：监听万一没挂上（卡片被别家 UI 重建等），也能跟上玩家拖动。
			// 只认「非 0」的变化——0 更像是原版 / MoreCompany 把滑块回写成 0 的副作用，
			// 真被它盖掉了，等级也不会退化成静音。
			_voiceLevel[index] = num;
			_voiceMuted[index] = false;
		}
		if (_voiceMuted[index])
		{
			return VoiceMuteValue;
		}
		// 这里只写 0..1 的比例，放大成 dB 是 SoundManager 里 x16 那一步的事。
		// 不再有「ratio 低于 VoiceMinRatio 就当静音」的隐式判定：那是「调小音量却突然全没声」的来源之一。
		return Mathf.Clamp01(_voiceLevel[index]);
	}

	// 玩家动了这张卡的拉条：以滑条为准刷新等级，并顺手解除静音（拖了就是想听）。
	internal static void SetVoiceLevel(int index, Slider slider)
	{
		if (index < 0 || index >= VoiceSlotMax)
		{
			return;
		}
		float num = Mathf.Clamp01(VoiceRatioOf(slider));
		_voiceLevel[index] = num;
		_voiceLevelKnown[index] = true;
		_voiceTouched[index] = true;
		if (_voiceMuted[index])
		{
			_voiceMuted[index] = false;
			LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] 静音自动解除：槽位" + index + "（滑条被拖动）"));
		}
	}

	// 槽位断线 / 换人：清掉静音与等级，免得下一位玩家一进来就继承上一位的静音状态。
	internal static void ResetVoiceAt(int index)
	{
		if (index < 0 || index >= VoiceSlotMax)
		{
			return;
		}
		_voiceMuted[index] = false;
		_voiceAnchor[index] = 0f;
		_voiceSaved[index] = 0f;
		_voiceLevel[index] = 0f;
		_voiceLevelKnown[index] = false;
		_voiceTouched[index] = false;
	}

	internal static void SetMuted(int index, bool muted, Slider slider)
	{
		if (index < 0 || index >= VoiceSlotMax)
		{
			return;
		}
		float num = VoiceRatioOf(slider);
		if (muted)
		{
			_voiceAnchor[index] = num;
			_voiceLevel[index] = num;
			_voiceLevelKnown[index] = true;
			if ((Object)slider != (Object)null)
			{
				_voiceSaved[index] = slider.value;
			}
			_voiceMuted[index] = true;
			return;
		}
		// 解除静音：只翻标记，不去改写 slider.value。
		// 写 value 会触发 onValueChanged，反过来又被当成"玩家拖了滑条"，两套状态互相打架。
		_voiceMuted[index] = false;
	}

	internal static int LocalClientId()
	{
		try
		{
			StartOfRound startOfRound = StartOfRound.Instance;
			if ((Object)startOfRound != (Object)null && (Object)startOfRound.localPlayerController != (Object)null)
			{
				return (int)startOfRound.localPlayerController.playerClientId;
			}
			GameNetworkManager gameNetworkManager = GameNetworkManager.Instance;
			if ((Object)gameNetworkManager != (Object)null && (Object)gameNetworkManager.localPlayerController != (Object)null)
			{
				return (int)gameNetworkManager.localPlayerController.playerClientId;
			}
		}
		catch
		{
		}
		return -1;
	}

	// 点静音时立刻推一次音量，不用等下一帧 postfix（拖动时才需要每帧跟）。
	// 这里直接从 playerListSlots 取数据，不再通过卡片字典反查 —— 少一层猜测就少一次错位。
	internal static void ApplyVoiceVolumes()
	{
		SoundManager sm = SoundManager.Instance;
		if ((Object)sm == (Object)null || sm.playerVoiceVolumes == null)
		{
			return;
		}
		PlayerListSlot[] array = VoiceSlots();
		if (array == null)
		{
			return;
		}
		int num = LocalClientId();
		for (int i = 0; i < array.Length; i++)
		{
			if (i >= sm.playerVoiceVolumes.Length)
			{
				break;
			}
			if (i == num)
			{
				continue;
			}
			PlayerListSlot playerListSlot = array[i];
			if (playerListSlot == null || !playerListSlot.isConnected)
			{
				continue;
			}
			sm.playerVoiceVolumes[i] = VoiceGain(i, playerListSlot.volumeSlider);
		}
	}

	private static float VoiceRatioOf(Slider slider)
	{
		if ((Object)slider == (Object)null)
		{
			return 1f;
		}
		float num = slider.maxValue;
		if (num <= 0.001f)
		{
			num = 1f;
		}
		return Mathf.Clamp01(slider.value / num);
	}

	// ───────────────────── 音量控制条（麦克风 / 百分比 / √）─────────────────────
	// 需求原话：麦克风图标 + 百分比输入框 + √。图标负责解释"这是调你能听到的这个人的声音大小"，
	// 输入 90 就是 90%，点勾才写回音量链路，所有玩家默认 50%。
	//
	// 两条入口共用同一本音量账（_voiceLevel）：
	//   拖滑条  → SetVoiceLevel → 账本，输入框每帧读账本显示；
	//   敲数字点勾 → SetVoicePercent → 账本 + 把滑条静默拨到同一位置。
	// 所以两边永远不会互相打脸（这也是之前"调完又弹回去"的病根）。

	/// <summary>每帧校一次：控件在不在、默认 50% 有没有写、按钮有没有绑上。</summary>
	private static void EnsureVolumeControl(Card card)
	{
		if (card == null || (Object)card.Slot == (Object)null)
		{
			return;
		}
		if ((Object)card.VolRoot == (Object)null)
		{
			Transform old = ((Transform)card.Slot).Find("LethalMenuUIVolRoot");
			RectTransform exist = (RectTransform)((old is RectTransform) ? old : null);
			card.VolRoot = ((Object)exist != (Object)null) ? exist : BuildVolumeControl(card);
			if ((Object)card.VolRoot == (Object)null)
			{
				return;
			}
			// Slot 是原版对象，卡片结构重建时它会在、但上面的槽位引用全没了：
			// 先照着名字把引用认回来；认不全（被别家 UI 动过）就拆掉重建，绝不留半套控件。
			AdoptVolumeControl(card);
			if ((Object)card.VolField == (Object)null || (Object)card.VolApply == (Object)null || (Object)card.VolMic == (Object)null)
			{
				GameObject stale = ((Component)card.VolRoot).gameObject;
				stale.SetActive(false);
				Object.Destroy((Object)stale);
				card.VolRoot = BuildVolumeControl(card);
				card.VolBound = false;
			}
		}
		if ((Object)card.VolRoot == (Object)null)
		{
			return;
		}
		if (!card.VolReady)
		{
			card.VolReady = true;
			// 默认所有人 50%：只在这个槽位"还没被玩家动过"时写一次，
			// 之后不管拖滑条还是敲数字，都以玩家最后一次设定为准（换人时会 ResetVoiceAt 清回去）。
			int index = SlotIndexOf(card.Slot, card.SliderComp);
			if (index >= 0 && index < VoiceSlotMax && !_voiceTouched[index])
			{
				card.SlotCache = index;
				SetVoicePercent(index, card.SliderComp, 0.5f);
			}
		}
		if (!card.VolBound)
		{
			card.VolBound = BindVolumeControl(card);
		}
	}

	private static RectTransform BuildVolumeControl(Card card)
	{
		GameObject rootGo = new GameObject("LethalMenuUIVolRoot");
		rootGo.transform.SetParent((Transform)card.Slot, false);
		RectTransform root = rootGo.AddComponent<RectTransform>();
		root.anchorMin = new Vector2(0.5f, 0.5f);
		root.anchorMax = new Vector2(0.5f, 0.5f);
		root.pivot = new Vector2(0.5f, 0.5f);

		// 麦克风图标 = 麦头（胶囊）+ 支杆 + 底座，三块小圆角图拼的。
		// 不用字体里的麦克风字符：换个字体就成豆腐块，自绘永远长一个样。
		card.VolMic = MakePart((Transform)root, "LethalMenuUIVolMic", MicInk, false);
		StretchChild(MakePart((Transform)card.VolMic, "Head", MicInk, false), 0.35f, 0.34f, 0.65f, 1f);
		StretchChild(MakePart((Transform)card.VolMic, "Stem", MicInk, false), 0.455f, 0.13f, 0.545f, 0.35f);
		StretchChild(MakePart((Transform)card.VolMic, "Foot", MicInk, false), 0.24f, 0f, 0.76f, 0.13f);

		// 百分比输入框：淡白底，点一下进入编辑态（自己去读键盘，不用 TMP_InputField 那套
		// 依赖 EventSystem 焦点的东西 —— ESC 面板里焦点很容易被原版按钮抢走）。
		card.VolField = MakePart((Transform)root, "LethalMenuUIVolField", FieldBg, true);
		card.VolFieldImg = ((Component)card.VolField).GetComponent<Image>();
		Button fieldBtn = ((Component)card.VolField).gameObject.AddComponent<Button>();
		fieldBtn.targetGraphic = (Graphic)(object)card.VolFieldImg;
		TintButton(fieldBtn, Color.white, Color.white, PressedInk);
		card.VolText = EnsureLabel(card.VolField, "LethalMenuUIVolText", "50%", card.NameTmp);
		if ((Object)card.VolText != (Object)null)
		{
			card.VolText.fontSize = 13f;
			card.VolText.enableAutoSizing = true;
			card.VolText.fontSizeMin = 7f;
			card.VolText.fontSizeMax = 13f;
			card.VolText.enableWordWrapping = false;
			card.VolText.alignment = (TextAlignmentOptions)514;
			((Graphic)card.VolText).color = ButtonLabel;
			((Graphic)card.VolText).raycastTarget = false;
		}

		// 勾按钮：确认并实时应用。
		card.VolApply = MakePart((Transform)root, "LethalMenuUIVolApply", BtnIdle, true);
		card.VolApplyImg = ((Component)card.VolApply).GetComponent<Image>();
		Button applyBtn = ((Component)card.VolApply).gameObject.AddComponent<Button>();
		applyBtn.targetGraphic = (Graphic)(object)card.VolApplyImg;
		TintButton(applyBtn, Color.white, Color.white, PressedInk);
		card.VolCheckA = MakePart((Transform)card.VolApply, "BarA", ButtonLabel, false);
		card.VolCheckB = MakePart((Transform)card.VolApply, "BarB", ButtonLabel, false);
		return root;
	}

	/// <summary>照着名字把已经存在的控件引用认回来（卡片结构重建后 Slot 上的老控件还在）。</summary>
	private static void AdoptVolumeControl(Card card)
	{
		if ((Object)card.VolRoot == (Object)null)
		{
			return;
		}
		Transform root = (Transform)card.VolRoot;
		if ((Object)card.VolMic == (Object)null)
		{
			card.VolMic = FindDeep(root, "LethalMenuUIVolMic");
		}
		if ((Object)card.VolField == (Object)null)
		{
			card.VolField = FindDeep(root, "LethalMenuUIVolField");
		}
		if ((Object)card.VolField != (Object)null)
		{
			if ((Object)card.VolFieldImg == (Object)null)
			{
				card.VolFieldImg = ((Component)card.VolField).GetComponent<Image>();
			}
			if ((Object)card.VolText == (Object)null)
			{
				card.VolText = EnsureLabel(card.VolField, "LethalMenuUIVolText", "", card.NameTmp);
			}
		}
		if ((Object)card.VolApply == (Object)null)
		{
			card.VolApply = FindDeep(root, "LethalMenuUIVolApply");
		}
		if ((Object)card.VolApply != (Object)null)
		{
			if ((Object)card.VolApplyImg == (Object)null)
			{
				card.VolApplyImg = ((Component)card.VolApply).GetComponent<Image>();
			}
			if ((Object)card.VolCheckA == (Object)null)
			{
				card.VolCheckA = FindDeep((Transform)card.VolApply, "BarA");
			}
			if ((Object)card.VolCheckB == (Object)null)
			{
				card.VolCheckB = FindDeep((Transform)card.VolApply, "BarB");
			}
		}
	}

	private static bool BindVolumeControl(Card card)
	{
		Button fieldBtn = ((Object)card.VolField != (Object)null) ? ((Component)card.VolField).GetComponent<Button>() : null;
		Button applyBtn = ((Object)card.VolApply != (Object)null) ? ((Component)card.VolApply).GetComponent<Button>() : null;
		if ((Object)fieldBtn == (Object)null || (Object)applyBtn == (Object)null)
		{
			return false;
		}
		((UnityEvent)fieldBtn.onClick).RemoveAllListeners();
		((UnityEvent)fieldBtn.onClick).AddListener((UnityAction)delegate
		{
			BeginVolumeEdit(card);
		});
		((UnityEvent)applyBtn.onClick).RemoveAllListeners();
		((UnityEvent)applyBtn.onClick).AddListener((UnityAction)delegate
		{
			CommitVolumeEdit();
		});
		return true;
	}

	/// <summary>把 [图标][滑条][输入框][√] 摆进卡片那一条音量行，整体居中。</summary>
	private static void LayoutVolumeRow(Card c, float num11, float y2, float num4)
	{
		if (c == null)
		{
			return;
		}
		if ((Object)c.VolRoot == (Object)null)
		{
			// 控件还没建起来（切主题途中）：滑条先按原样铺满，别让它缩在左边。
			SetPosSoft(c.Slider, 0f, y2, num11, num4);
			return;
		}
		float h = num4;
		float iconW = Mathf.Clamp(h, 12f, 20f);
		float gap = 4f;
		float fieldW = Mathf.Clamp(iconW * 2.6f, 34f, 52f);
		float applyW = Mathf.Clamp(iconW * 1.15f, 15f, 23f);
		float left = (0f - num11) * 0.5f;
		float sliderW = Mathf.Max(26f, num11 - iconW - fieldW - applyW - gap * 3f);
		float iconX = left + iconW * 0.5f;
		float sliderX = left + iconW + gap + sliderW * 0.5f;
		float fieldX = left + iconW + gap + sliderW + gap + fieldW * 0.5f;
		float applyX = left + iconW + gap + sliderW + gap + fieldW + gap + applyW * 0.5f;
		SetPosSoft(c.Slider, sliderX, y2, sliderW, h);
		SetPosSoft(c.VolMic, iconX, y2, iconW, h);
		SetPosSoft(c.VolField, fieldX, y2, fieldW, h);
		SetPosSoft(c.VolApply, applyX, y2, applyW, h);
		// 勾：一短一长两条粗线，按按钮实际尺寸算长度和角度，卡片宽窄变化也还是那个 ✓。
		float thick = Mathf.Max(1.6f, h * 0.14f);
		PlaceBar(c.VolCheckA, (0f - applyW) * 0.15f, (0f - h) * 0.09f, applyW * 0.48f, thick, -52f);
		PlaceBar(c.VolCheckB, applyW * 0.11f, 0f, applyW * 0.66f, thick, 38f);
	}

	/// <summary>每帧刷新：显示当前百分比 / 编辑中显示已敲的字符 + 闪的光标。</summary>
	private static void PaintVolume(Card card)
	{
		if (card == null || (Object)card.VolRoot == (Object)null)
		{
			return;
		}
		// 自己那条听不到自己（原版不给本地玩家发声音通道），整条控件不显示，省得点出一堆没用的交互。
		bool show = !card.Local;
		if (((Component)card.VolRoot).gameObject.activeSelf != show)
		{
			((Component)card.VolRoot).gameObject.SetActive(show);
		}
		if (!show)
		{
			return;
		}
		int index = SlotIndexOf(card.Slot, card.SliderComp);
		if (index < 0)
		{
			// 槽位一时找不到（列表正在重排）就退回上次缓存，别让输入框空成 0%。
			index = card.SlotCache;
		}
		bool editing = index >= 0 && _editSlot == index && _editCard == card;
		if ((Object)card.VolFieldImg != (Object)null)
		{
			Color wantField = editing ? FieldBgEdit : FieldBg;
			if (((Graphic)card.VolFieldImg).color != wantField)
			{
				((Graphic)card.VolFieldImg).color = wantField;
			}
		}
		if ((Object)card.VolApplyImg != (Object)null)
		{
			Color wantApply = card.Muted ? BtnRed : BtnIdle;
			if (((Graphic)card.VolApplyImg).color != wantApply)
			{
				((Graphic)card.VolApplyImg).color = wantApply;
			}
		}
		if ((Object)card.VolText != (Object)null)
		{
			string text;
			if (editing)
			{
				// 没有真输入框，就自己画个闪的竖线当光标 —— 玩家能看见"字敲进去了"。
				text = _editBuf + ((Time.unscaledTime % 0.9f < 0.55f) ? "|" : " ");
			}
			else
			{
				text = Mathf.RoundToInt(VolumeRatioOfSlot(index, card.SliderComp) * 100f) + "%";
			}
			if (card.VolText.text != text)
			{
				card.VolText.text = text;
			}
			Color wantText = card.Muted ? SliderFillMute : ButtonLabel;
			if (((Graphic)card.VolText).color != wantText)
			{
				((Graphic)card.VolText).color = wantText;
			}
		}
	}

	private static float VolumeRatioOfSlot(int index, Slider slider)
	{
		if (index >= 0 && index < VoiceSlotMax && _voiceLevelKnown[index])
		{
			return Mathf.Clamp01(_voiceLevel[index]);
		}
		return VoiceRatioOf(slider);
	}

	/// <summary>把百分比写进音量账，并把滑条静默拨到同一位置（不触发 onValueChanged）。</summary>
	private static void SetVoicePercent(int index, Slider slider, float pct)
	{
		if (index < 0 || index >= VoiceSlotMax)
		{
			return;
		}
		float level = Mathf.Clamp01(pct);
		_voiceLevel[index] = level;
		_voiceLevelKnown[index] = true;
		_voiceTouched[index] = true;
		if (_voiceMuted[index])
		{
			// 跟拖滑条一个规矩：调音量就顺手解除静音，不然"点了勾还是没声"最招人烦。
			_voiceMuted[index] = false;
			LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] 输入框确认音量，槽位 " + index + " 的静音自动解除"));
		}
		if ((Object)slider != (Object)null)
		{
			float max = (slider.maxValue > 0.0001f) ? slider.maxValue : 1f;
			slider.SetValueWithoutNotify(level * max);
		}
		ApplyVoiceVolumes();
		RefreshVoiceFilters();
		LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] 音量设定：槽位 " + index + " = " + Mathf.RoundToInt(level * 100f) + "%"));
	}

	/// <summary>点完勾要立刻见效：把刚写进去的比例推给混音器，不等下一帧原版流程。</summary>
	private static void RefreshVoiceFilters()
	{
		try
		{
			SoundManager sm = SoundManager.Instance;
			if ((Object)sm == (Object)null)
			{
				return;
			}
			MethodInfo m = ((object)sm).GetType().GetMethod("SetPlayerVoiceFilters", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (m != null)
			{
				m.Invoke(sm, null);
			}
		}
		catch
		{
		}
	}

	private static void BeginVolumeEdit(Card card)
	{
		if (card == null || card.Local)
		{
			return;
		}
		int index = SlotIndexOf(card.Slot, card.SliderComp);
		if (index < 0)
		{
			return;
		}
		if (_editSlot == index && _editCard == card)
		{
			// 已经在这张卡上敲字了，再点一下输入框不算重来：别把刚敲的数字吃掉。
			return;
		}
		// 进编辑就把上一次的输入清掉：玩家点进输入框就是要重敲一个数，
		// 留着旧值会变成"50 后面又接了 90"这种鬼东西。
		_editSlot = index;
		_editCard = card;
		_editBuf = "";
	}

	private static void CommitVolumeEdit()
	{
		Card card = _editCard;
		int index = _editSlot;
		string buf = _editBuf;
		_editSlot = -1;
		_editCard = null;
		_editBuf = "";
		if (card == null || (Object)card.Slot == (Object)null || index < 0)
		{
			return;
		}
		if (buf.Length <= 0)
		{
			// 一个字都没敲就点勾：当作"我看看"，别把人家音量改成 0。
			return;
		}
		int pct;
		if (!int.TryParse(buf, out pct))
		{
			return;
		}
		pct = Mathf.Clamp(pct, 0, 100);
		SetVoicePercent(index, card.SliderComp, (float)pct / 100f);
	}

	private static void CancelVolumeEdit()
	{
		_editSlot = -1;
		_editCard = null;
		_editBuf = "";
	}

	/// <summary>编辑态下每帧收键盘：数字、退格、回车确认、Esc 放弃、点到别处也算确认。</summary>
	private static void VolumeEditTick()
	{
		if (_editSlot < 0)
		{
			return;
		}
		Card card = _editCard;
		if (card == null || (Object)card.Slot == (Object)null || (Object)card.VolRoot == (Object)null)
		{
			CancelVolumeEdit();
			return;
		}
		string typed = TypedChars();
		if (typed != null)
		{
			for (int i = 0; i < typed.Length; i++)
			{
				char ch = typed[i];
				if (ch >= '0' && ch <= '9')
				{
					if (_editBuf.Length < 3)
					{
						_editBuf += ch;
					}
				}
				else if (ch == '\b')
				{
					if (_editBuf.Length > 0)
					{
						_editBuf = _editBuf.Substring(0, _editBuf.Length - 1);
					}
				}
				else if (ch == '\n' || ch == '\r')
				{
					CommitVolumeEdit();
					return;
				}
			}
		}
		else
		{
			// 老输入接口读不到字（新输入系统独占）时，退回逐键反射读 Input System。
			for (int d = 0; d <= 9; d++)
			{
				if (_editBuf.Length >= 3)
				{
					break;
				}
				if (KeyPressed("Digit" + d) || KeyPressed("Numpad" + d))
				{
					_editBuf += d;
				}
			}
			if (KeyPressed("Backspace") && _editBuf.Length > 0)
			{
				_editBuf = _editBuf.Substring(0, _editBuf.Length - 1);
			}
			if (KeyPressed("Enter") || KeyPressed("NumpadEnter"))
			{
				CommitVolumeEdit();
				return;
			}
			if (KeyPressed("Escape"))
			{
				CancelVolumeEdit();
				return;
			}
		}
		// 点到自己这两个控件之外的地方，等于"失焦提交"，跟正常输入框一个手感。
		if (MousePressed())
		{
			Vector2 pos = MousePosition();
			if (!RectContains(card.VolField, pos) && !RectContains(card.VolApply, pos))
			{
				CommitVolumeEdit();
			}
		}
	}

	// ── 输入读取小工具（都做了"老接口不可用就换新接口"的双通道）──
	private static bool _oldInputDead;

	private static string TypedChars()
	{
		if (!_oldInputDead)
		{
			try
			{
				return Input.inputString;
			}
			catch
			{
				_oldInputDead = true;
			}
		}
		return null;
	}

	private static bool MousePressed()
	{
		if (!_oldInputDead)
		{
			try
			{
				return Input.GetMouseButtonDown(0);
			}
			catch
			{
				_oldInputDead = true;
			}
		}
		return MousePressedThisFrame();
	}

	private static void EnsureKeyboardReaders()
	{
		if (_kbReady)
		{
			return;
		}
		_kbReady = true;
		try
		{
			Type kbType = FindType("UnityEngine.InputSystem.Keyboard");
			Type keyType = FindType("UnityEngine.InputSystem.Key");
			Type btnType = FindType("UnityEngine.InputSystem.Controls.ButtonControl");
			if (kbType == null || keyType == null || btnType == null)
			{
				return;
			}
			_kbKeyEnum = keyType;
			_kbCurrent = kbType.GetProperty("current", BindingFlags.Static | BindingFlags.Public);
			_kbItem = kbType.GetProperty("Item", new Type[1] { keyType });
			_kbPressed = btnType.GetProperty("wasPressedThisFrame", BindingFlags.Instance | BindingFlags.Public);
		}
		catch
		{
			_kbCurrent = null;
			_kbItem = null;
			_kbPressed = null;
		}
	}

	private static bool KeyPressed(string keyName)
	{
		EnsureKeyboardReaders();
		if (_kbCurrent == null || _kbItem == null || _kbPressed == null || _kbKeyEnum == null)
		{
			return false;
		}
		try
		{
			object kb = _kbCurrent.GetValue(null, null);
			if (kb == null)
			{
				return false;
			}
			object ctrl = _kbItem.GetValue(kb, new object[1] { Enum.Parse(_kbKeyEnum, keyName) });
			if (ctrl == null)
			{
				return false;
			}
			return (bool)_kbPressed.GetValue(ctrl, null);
		}
		catch
		{
			return false;
		}
	}

	private static bool MousePressedThisFrame()
	{
		if (!_mouseReady)
		{
			_mouseReady = true;
			try
			{
				Type mouseType = FindType("UnityEngine.InputSystem.Mouse");
				Type btnType = FindType("UnityEngine.InputSystem.Controls.ButtonControl");
				if (mouseType != null && btnType != null)
				{
					_mouseCurrent = mouseType.GetProperty("current", BindingFlags.Static | BindingFlags.Public);
					_mouseLeft = mouseType.GetProperty("leftButton", BindingFlags.Instance | BindingFlags.Public);
					_mousePressed = btnType.GetProperty("wasPressedThisFrame", BindingFlags.Instance | BindingFlags.Public);
				}
			}
			catch
			{
			}
		}
		if (_mouseCurrent == null || _mouseLeft == null || _mousePressed == null)
		{
			return false;
		}
		try
		{
			object mouse = _mouseCurrent.GetValue(null, null);
			if (mouse == null)
			{
				return false;
			}
			object left = _mouseLeft.GetValue(mouse, null);
			if (left == null)
			{
				return false;
			}
			return (bool)_mousePressed.GetValue(left, null);
		}
		catch
		{
			return false;
		}
	}

	private static bool RectContains(RectTransform rt, Vector2 screenPos)
	{
		if ((Object)rt == (Object)null || !((Component)rt).gameObject.activeInHierarchy)
		{
			return false;
		}
		Transform parent = ((Transform)rt).parent;
		return RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, CanvasCam((RectTransform)((parent is RectTransform) ? parent : null)));
	}

	private static RectTransform MakePart(Transform parent, string name, Color color, bool hot)
	{
		GameObject go = new GameObject(name);
		go.transform.SetParent(parent, false);
		RectTransform rt = go.AddComponent<RectTransform>();
		rt.anchorMin = new Vector2(0.5f, 0.5f);
		rt.anchorMax = new Vector2(0.5f, 0.5f);
		rt.pivot = new Vector2(0.5f, 0.5f);
		Image img = go.AddComponent<Image>();
		((Graphic)img).raycastTarget = hot;
		ApplyRound(img, color);
		((Graphic)img).raycastTarget = hot;
		return rt;
	}

	private static void StretchChild(RectTransform rt, float minX, float minY, float maxX, float maxY)
	{
		if ((Object)rt == (Object)null)
		{
			return;
		}
		rt.anchorMin = new Vector2(minX, minY);
		rt.anchorMax = new Vector2(maxX, maxY);
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;
	}

	private static void TintButton(Button btn, Color normal, Color highlighted, Color pressed)
	{
		if ((Object)btn == (Object)null)
		{
			return;
		}
		ColorBlock cb = btn.colors;
		cb.normalColor = normal;
		cb.highlightedColor = highlighted;
		cb.pressedColor = pressed;
		cb.selectedColor = normal;
		cb.colorMultiplier = 1f;
		cb.fadeDuration = 0.08f;
		btn.colors = cb;
	}

	/// <summary>线段摆放：只写真的变了的值，避免每帧把 Canvas 标脏（滑条会跟着抖）。</summary>
	private static void PlaceBar(RectTransform rt, float cx, float cy, float len, float thick, float deg)
	{
		if ((Object)rt == (Object)null)
		{
			return;
		}
		float w = Mathf.Max(1.5f, len);
		float h = Mathf.Max(1.4f, thick);
		Vector2 size = rt.sizeDelta;
		if (Mathf.Abs(size.x - w) > 0.05f || Mathf.Abs(size.y - h) > 0.05f)
		{
			rt.sizeDelta = new Vector2(w, h);
		}
		Vector2 pos = rt.anchoredPosition;
		if (Mathf.Abs(pos.x - cx) > 0.05f || Mathf.Abs(pos.y - cy) > 0.05f)
		{
			rt.anchoredPosition = new Vector2(cx, cy);
		}
		Quaternion rot = Quaternion.Euler(0f, 0f, deg);
		if (rt.localRotation != rot)
		{
			rt.localRotation = rot;
		}
	}


	// 卡片底板：底色在常态表面 / 悬停表面之间走过渡通道，目标只变一次就只开一次通道。
	private static void TintCardBg(Card card)
	{
		if (card == null || (Object)card.Bg == (Object)null)
		{
			return;
		}
		Image img = ((Component)card.Bg).GetComponent<Image>();
		if ((Object)img == (Object)null)
		{
			return;
		}
		// 只校正圆角与类型，不回写颜色：底色归过渡通道管，这里再写一遍会和通道互相打架。
		Sprite round = RoundSprite(RoundRadius.Lg);
		if ((Object)img.sprite != (Object)round)
		{
			img.sprite = round;
		}
		if (img.type != UnityEngine.UI.Image.Type.Sliced)
		{
			img.type = UnityEngine.UI.Image.Type.Sliced;
		}
		bool hover = (Object)card.Slot != (Object)null && RectContains(card.Slot, MousePosition());
		Color want = (hover ? CardHoverBg : CardBg);
		if (card.BgState == null)
		{
			card.BgState = UiMotion.Attach((Graphic)img);
			((Graphic)img).color = want;
			card.BgWant = want;
			return;
		}
		if (card.BgWant != want)
		{
			card.BgWant = want;
			card.BgState.SetColor(want, UiMotion.HoverDuration, MotionCurve.Standard);
		}
	}

	// 摘掉这张卡的全部外观过渡器：切回 Vanilla 后通道不能再往 Graphic 上写主题色。
	private static void ClearCardTransitions(Card card)
	{
		if (card == null)
		{
			return;
		}
		if (card.BgState != null)
		{
			card.BgState.Finish();
			card.BgState = null;
		}
		if (card.FillState != null)
		{
			card.FillState.Finish();
			card.FillState = null;
		}
		if (card.MuteState != null)
		{
			card.MuteState.Finish();
			card.MuteState = null;
		}
	}

	// 记住原版滑条子图在被我改色改圆角之前的模样，切回 Vanilla 时逐项写回去。
	private static void RememberSliderImage(Card c, Image img)
	{
		if (c == null || (Object)img == (Object)null)
		{
			return;
		}
		if (c.SliderImgs == null)
		{
			c.SliderImgs = new List<Image>(4);
			c.SliderColors = new List<Color>(4);
			c.SliderSprites = new List<Sprite>(4);
			c.SliderTypes = new List<Image.Type>(4);
		}
		if (c.SliderImgs.Contains(img))
		{
			return;
		}
		c.SliderImgs.Add(img);
		c.SliderColors.Add(((Graphic)img).color);
		c.SliderSprites.Add(img.sprite);
		c.SliderTypes.Add(img.type);
	}

	// Vanilla 还原：把滑条三件套的 sprite / type / color 按快照写回去。
	private static void RestoreSliderImages(Card card)
	{
		if (card == null || card.SliderImgs == null)
		{
			return;
		}
		for (int i = 0; i < card.SliderImgs.Count; i++)
		{
			Image img = card.SliderImgs[i];
			if ((Object)img == (Object)null)
			{
				continue;
			}
			if (i < card.SliderSprites.Count && (Object)img.sprite != (Object)card.SliderSprites[i])
			{
				img.sprite = card.SliderSprites[i];
			}
			if (i < card.SliderTypes.Count && img.type != card.SliderTypes[i])
			{
				img.type = card.SliderTypes[i];
			}
			if (i < card.SliderColors.Count)
			{
				((Graphic)img).color = card.SliderColors[i];
			}
		}
		card.SliderImgs = null;
		card.SliderColors = null;
		card.SliderSprites = null;
		card.SliderTypes = null;
	}

	private static void EnsureCardLine(Card c)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Expected Obj, but got Unknown
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Expected Obj, but got Unknown
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Expected Obj, but got Unknown
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		if (c == null || (Object)c.Slot == (Object)null)
		{
			return;
		}

		if ((Object)c.Line == (Object)null)
		{
			GameObject val = new GameObject("LethalMenuUICardLine");
			val.transform.SetParent((Transform)c.Slot, false);
			RectTransform line = val.AddComponent<RectTransform>();
			Image val2 = val.AddComponent<Image>();
			((Graphic)val2).raycastTarget = false;
			c.Line = line;
		}

		// 0.0.2：分隔线颜色每拍跟随主题（旧版只在创建时写一次，热切主题后停在旧色）。
		Image lineImg = ((Component)c.Line).GetComponent<Image>();
		if ((Object)lineImg != (Object)null)
		{
			ApplyRound(lineImg, CardLine, RoundRadius.Xs);
		}
	}

	private static void EnsureRingPad(Card card, RectTransform frame)
	{
		//IL_0004: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Expected Obj, but got Unknown
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Expected Obj, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Expected Obj, but got Unknown
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Expected Obj, but got Unknown
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Expected Obj, but got Unknown
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		if (card != null && !((Object)frame == (Object)null) && !((Object)card.Slot == (Object)null))
		{
			Transform val = ((Transform)card.Slot).Find("LethalMenuUIRing");
			RectTransform val2 = (RectTransform)((val is RectTransform) ? val : null);
			if ((Object)val2 == (Object)null)
			{
				GameObject val3 = new GameObject("LethalMenuUIRing");
				val3.transform.SetParent((Transform)card.Slot, false);
				val2 = val3.AddComponent<RectTransform>();
				Image val4 = val3.AddComponent<Image>();
				((Graphic)val4).raycastTarget = false;
				card.Ring = val2;
			}
			// 环色跟随主题每拍刷新（Classic 主题橙 / Minimal 透明）。
			Image ringImg = ((Component)val2).GetComponent<Image>();
			if ((Object)ringImg != (Object)null)
			{
				ApplyRound(ringImg, AvatarRing, RoundRadius.Sm);
			}
			((Transform)val2).SetSiblingIndex(((Transform)frame).GetSiblingIndex());
			card.Ring = val2;
		}
	}

	private static void EnsureRing(RectTransform frame)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Expected Obj, but got Unknown
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Expected Obj, but got Unknown
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_007b: Unknown result type (might be due to invalid IL or missing references)
		if ((Object)frame == (Object)null)
		{
			return;
		}
		Image component = ((Component)frame).GetComponent<Image>();
		if (!((Object)component == (Object)null))
		{
			// 这个 Image 同时是头像的 Mask 图形：color.a 为 0 时 Unity 会 cull 渲染器、
			// 不写 stencil，子物体头像会被整块裁掉（表现为头像消失只剩空洞），故必须保持不透明底色。
			// 另外用户要求"圆角不要"：Mask 图形必须是直角矩形，头像才会被裁成方块，
			// 所以这里用 SetSquare 把 sprite/类型一起清掉，只改颜色四个角还是圆的。
			// 底板固定这一支半透明黑：不再读组件自身的颜色。
			// 读原值的老写法在"原版白底还没被我们改过"的头一次会原样保留白色，
			// 方形遮罩一上去就是一块白方块，比圆角还难看。
			// 遮罩底色改吃主题的"底块遮罩"令牌：Classic 暖炭、Minimal 纯黑，且始终不透明。
			Color padColor = ThemeUi.Tokens.PlateMask;
			SetSquare(component, padColor);
			Outline val = ((Component)frame).GetComponent<Outline>();
			if ((Object)val == (Object)null)
			{
				val = ((Component)frame).gameObject.AddComponent<Outline>();
			}
			((Shadow)val).effectColor = AvatarRing;
			((Shadow)val).effectDistance = new Vector2(1.5f, -1.5f);
			((Shadow)val).useGraphicAlpha = true;
		}
	}

	private static void DressSlider(Card c)
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Expected Obj, but got Unknown
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Expected Obj, but got Unknown
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0056: Expected Obj, but got Unknown
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Expected Obj, but got Unknown
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Expected Obj, but got Unknown
		//IL_006e: Expected Obj, but got Unknown
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Expected Obj, but got Unknown
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Expected Obj, but got Unknown
		//IL_00ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_0102: Unknown result type (might be due to invalid IL or missing references)
		//IL_0117: Unknown result type (might be due to invalid IL or missing references)
		//IL_012c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0141: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_015e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0169: Expected Obj, but got Unknown
		//IL_018d: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e9: Unknown result type (might be due to invalid IL or missing references)
		if (c == null || c.SliderDressed || (Object)c.Slider == (Object)null)
		{
			return;
		}
		Image[] componentsInChildren = ((Component)c.Slider).GetComponentsInChildren<Image>(true);
		if (componentsInChildren == null || componentsInChildren.Length == 0)
		{
			return;
		}
		Transform val = (Transform)(object)FindPrefix((Transform)c.Slider, "Slider");
		if ((Object)val == (Object)null || (Object)val == (Object)c.Slider)
		{
			val = (Transform)c.Slider;
		}
		Transform val2 = val.Find("LethalMenuUITrack");
		RectTransform val3 = (RectTransform)((val2 is RectTransform) ? val2 : null);
		if ((Object)val3 == (Object)null)
		{
			GameObject val4 = new GameObject("LethalMenuUITrack");
			val4.transform.SetParent(val, false);
			val3 = val4.AddComponent<RectTransform>();
			Image val5 = val4.AddComponent<Image>();
			((Graphic)val5).raycastTarget = false;
			ApplyRound(val5, SliderTrack, RoundRadius.Xs);
			((Transform)val3).SetAsFirstSibling();
		}
		val3.anchorMin = new Vector2(0f, 0.5f);
		val3.anchorMax = new Vector2(1f, 0.5f);
		val3.pivot = new Vector2(0.5f, 0.5f);
		val3.offsetMin = new Vector2(0f, -3f);
		val3.offsetMax = new Vector2(0f, 3f);
		int num = 1;
		foreach (Image val6 in componentsInChildren)
		{
			if ((Object)val6 == (Object)null)
			{
				continue;
			}
			string name = ((Object)val6).name;
			if (name != null)
			{
				if (name.IndexOf("Background", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					// 原版底槽整条抹成透明：暗卡片上再压一块更深的长方形，只显得脏。
					// 只改颜色不改 raycastTarget，点滑条任何位置都还能直接跳到该位置。
					RememberSliderImage(c, val6);
					ApplyRound(val6, SliderBlank, RoundRadius.Xs);
					num++;
				}
				else if (name.IndexOf("Fill", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					// Fill 如果是 Image.Type.Filled（靠 fillAmount 表示进度），
					// 被我们改成 Sliced 之后 fillAmount 就彻底失效 —— 填充永远满格，
					// 看起来就是"滑条拖了没反应"。这里必须保留它原来的 Filled 类型。
					RememberSliderImage(c, val6);
					ApplyRound(val6, SliderFill, RoundRadius.Xs, keepType: true);
					c.FillImg = val6;
					num++;
				}
				else if (name.IndexOf("Handle", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					// 拖柄跟进主题前景色：原版白色小方块在暗底上太生硬，也看不出"能拖"。
					RememberSliderImage(c, val6);
					ApplyRound(val6, ThemeUi.Tokens.OnSurface, RoundRadius.Xs, keepType: true);
					num++;
				}
			}
		}
		if (num > 0)
		{
			c.SliderDressed = true;
		}
	}

	private static void EnsureAvatar(Card card)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected Obj, but got Unknown
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Expected Obj, but got Unknown
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Expected Obj, but got Unknown
		//IL_004f: Expected Obj, but got Unknown
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Expected Obj, but got Unknown
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Expected Obj, but got Unknown
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0096: Expected Obj, but got Unknown
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bc: Expected Obj, but got Unknown
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00df: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0118: Unknown result type (might be due to invalid IL or missing references)
		//IL_015d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0163: Expected Obj, but got Unknown
		//IL_0164: Unknown result type (might be due to invalid IL or missing references)
		//IL_016f: Expected Obj, but got Unknown
		//IL_0193: Unknown result type (might be due to invalid IL or missing references)
		//IL_019e: Expected Obj, but got Unknown
		//IL_01b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bd: Expected Obj, but got Unknown
		//IL_01be: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01de: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0208: Unknown result type (might be due to invalid IL or missing references)
		//IL_0213: Expected Obj, but got Unknown
		//IL_01a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0243: Unknown result type (might be due to invalid IL or missing references)
		//IL_024e: Expected Obj, but got Unknown
		//IL_018c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0192: Expected Obj, but got Unknown
		//IL_025b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0266: Unknown result type (might be due to invalid IL or missing references)
		//IL_0270: Expected Obj, but got Unknown
		//IL_0270: Expected Obj, but got Unknown
		if (card != null && !((Object)card.Slot == (Object)null) && (!((Object)card.AvatarFrame != (Object)null) || !((Object)((Transform)card.AvatarFrame).parent == (Object)card.Slot) || !((Object)card.Avatar != (Object)null)))
		{
			Transform val = ((Transform)card.Slot).Find("LethalMenuUIAvatarFrame");
			RectTransform val2 = (RectTransform)((val is RectTransform) ? val : null);
			if ((Object)val2 == (Object)null)
			{
				GameObject val3 = new GameObject("LethalMenuUIAvatarFrame");
				val3.transform.SetParent((Transform)card.Slot, false);
				val2 = val3.AddComponent<RectTransform>();
				RectTransform val4 = val2;
				Vector2 val5 = (val2.anchorMax = new Vector2(0.5f, 0.5f));
				Vector2 anchorMin = val5;
				val4.anchorMin = anchorMin;
				val2.pivot = new Vector2(0.5f, 0.5f);
				Image val7 = val3.AddComponent<Image>();
				// 方形遮罩：不加圆角，头像按直角裁出来（用户明确"圆角不要"）。
				SetSquare(val7, ThemeUi.Tokens.PlateMask);
				((Graphic)val7).raycastTarget = false;
				val3.AddComponent<Mask>().showMaskGraphic = true;
			}
			EnsureRing(val2);
			card.AvatarFrame = val2;
			Transform val8 = ((Transform)card.Slot).Find("LethalMenuUIAvatar");
			RectTransform val9 = (RectTransform)((val8 is RectTransform) ? val8 : null);
			if ((Object)val9 == (Object)null)
			{
				Transform val10 = ((Transform)val2).Find("LethalMenuUIAvatar");
				val9 = (RectTransform)((val10 is RectTransform) ? val10 : null);
			}
			if ((Object)val9 == (Object)null)
			{
				val9 = new GameObject("LethalMenuUIAvatar").AddComponent<RectTransform>();
			}
			((Transform)val9).SetParent((Transform)val2, false);
			val9.anchorMin = Vector2.zero;
			val9.anchorMax = Vector2.one;
			val9.pivot = new Vector2(0.5f, 0.5f);
			val9.offsetMin = Vector2.zero;
			val9.offsetMax = Vector2.zero;
			Image val11 = ((Component)val9).GetComponent<Image>();
			if ((Object)val11 == (Object)null)
			{
				val11 = ((Component)val9).gameObject.AddComponent<Image>();
			}
			((Graphic)val11).raycastTarget = false;
			val11.preserveAspect = true;
			card.Avatar = val11;
			int num = 1;
			if ((Object)card.Profile != (Object)null && (Object)((Transform)card.Profile).parent == (Object)card.Slot)
			{
				num = ((Transform)card.Profile).GetSiblingIndex() + 1;
			}
			if (num > ((Transform)card.Slot).childCount - 1)
			{
				num = ((Transform)card.Slot).childCount - 1;
			}
			if (num < 0)
			{
				num = 0;
			}
			((Transform)val2).SetSiblingIndex(num);
			EnsureRingPad(card, val2);
		}
	}

	private static void EnsureMute(Card card)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Expected Obj, but got Unknown
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Expected Obj, but got Unknown
		//IL_01b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c0: Expected Obj, but got Unknown
		//IL_01ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d9: Expected Obj, but got Unknown
		//IL_0201: Unknown result type (might be due to invalid IL or missing references)
		//IL_020c: Expected Obj, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Expected Obj, but got Unknown
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Expected Obj, but got Unknown
		//IL_0234: Unknown result type (might be due to invalid IL or missing references)
		//IL_023f: Expected Obj, but got Unknown
		//IL_0095: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Expected Obj, but got Unknown
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00da: Unknown result type (might be due to invalid IL or missing references)
		//IL_00de: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0105: Unknown result type (might be due to invalid IL or missing references)
		//IL_012b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0135: Expected Obj, but got Unknown
		//IL_0136: Unknown result type (might be due to invalid IL or missing references)
		//IL_013b: Unknown result type (might be due to invalid IL or missing references)
		//IL_013f: Unknown result type (might be due to invalid IL or missing references)
		//IL_015f: Unknown result type (might be due to invalid IL or missing references)
		//IL_017f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0189: Unknown result type (might be due to invalid IL or missing references)
		//IL_0283: Unknown result type (might be due to invalid IL or missing references)
		//IL_028e: Expected Obj, but got Unknown
		//IL_02a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b2: Expected Obj, but got Unknown
		if (card == null || (Object)card.Slot == (Object)null)
		{
			return;
		}
		if ((Object)card.Mute == (Object)null)
		{
			Transform val = ((Transform)card.Slot).Find("LethalMenuUIMuteButton");
			RectTransform val2 = (RectTransform)((val is RectTransform) ? val : null);
			if ((Object)val2 != (Object)null)
			{
				card.Mute = val2;
			}
			else
			{
				GameObject val3 = new GameObject("LethalMenuUIMuteButton");
				val3.transform.SetParent((Transform)card.Slot, false);
				RectTransform val4 = val3.AddComponent<RectTransform>();
				Vector2 val5 = (val4.anchorMax = new Vector2(0.5f, 0.5f));
				Vector2 anchorMin = val5;
				val4.anchorMin = anchorMin;
				val4.pivot = new Vector2(0.5f, 0.5f);
				Image val7 = val3.AddComponent<Image>();
				ApplyRound(val7, BtnIdle, RoundRadius.Sm);
				Button val8 = val3.AddComponent<Button>();
				((Selectable)val8).targetGraphic = (Graphic)val7;
				// 状态色只用中性乘子 + 令牌透明度，不再手写 1.15 / 0.8 这类亮度。
				TintButton(val8, Color.white, Color.white, PressedInk);
				card.Mute = val4;
				card.MuteImg = val7;
			}
		}
		if ((Object)card.Mute == (Object)null)
		{
			return;
		}
		if ((Object)card.MuteImg == (Object)null)
		{
			card.MuteImg = ((Component)card.Mute).GetComponent<Image>();
		}
		if ((Object)card.MuteLabel == (Object)null)
		{
			card.MuteLabel = EnsureLabel(card.Mute, "LethalMenuUIMuteLabel", "MUTE", ((Object)card.KickLabel != (Object)null) ? card.KickLabel : card.NameTmp);
		}
		if (card.MuteBound)
		{
			return;
		}
		Button component = ((Component)card.Mute).GetComponent<Button>();
		if ((Object)component != (Object)null)
		{
			((UnityEventBase)component.onClick).RemoveAllListeners();
			((UnityEvent)component.onClick).AddListener((UnityAction)(() =>
			{
				ToggleMute(card);
			}));
			card.MuteBound = true;
		}
	}

	private static void ToggleMute(Card card)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected Obj, but got Unknown
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Expected Obj, but got Unknown
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Expected Obj, but got Unknown
		if (card == null)
		{
			return;
		}
		Slider val = card.SliderComp;
		if ((Object)val == (Object)null && (Object)card.Slider != (Object)null)
		{
			val = (card.SliderComp = ((Component)card.Slider).GetComponentInChildren<Slider>(true));
		}
		int num = SlotIndexOf(card.Slot, val);
		if (num < 0)
		{
			LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] 静音：这张卡对不上玩家槽位，跳过（" + (((Object)card.Slot != (Object)null) ? ((Object)card.Slot).name : "空") + "）"));
			return;
		}
		if (num == LocalClientId() || card.Local)
		{
			LethalMenuUIPlugin.L.LogInfo((object)"[LethalMenuUI] 静音：这是本机玩家自己，游戏本来就不给自听回放，跳过");
			return;
		}
		bool flag = !IsMuted(num);
		SetMuted(num, flag, val);
		card.Muted = flag;
		ApplyVoiceVolumes();
		SoundManager sm = SoundManager.Instance;
		float num2 = ((Object)sm != (Object)null && sm.playerVoiceVolumes != null && num < sm.playerVoiceVolumes.Length) ? sm.playerVoiceVolumes[num] : -999f;
		LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] 静音切换：槽位" + num + " 玩家=" + ((card.NameTmp != null) ? card.NameTmp.text : "?") + " -> " + (flag ? "静音" : "恢复") + " 滑条=" + (((Object)val != (Object)null) ? val.value.ToString("F2") : "无") + " 写入=" + num2.ToString("F4")));
	}

	private static void KeepSliderVisible(Card card)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Expected Obj, but got Unknown
		// 本机玩家那条保持原版行为：不显示、也不做禁用态渲染。
		if (card != null && card.Local)
		{
			return;
		}
		if (card != null && (Object)card.Slider != (Object)null && !((Component)card.Slider).gameObject.activeSelf)
		{
			((Component)card.Slider).gameObject.SetActive(true);
		}
	}

	// 非 Vanilla 主题下：原版那条音量拉条（PlayerListSlot.volumeSliderContainer）整条藏掉，
	// 界面上只留 LethalMenuUI 自己排布的那一条。
	// 做法不是"藏滑条"，而是"藏容器、留滑条"：先把滑条从原版容器里搬到卡片上，再隐藏容器。
	// 顺序反了的话，滑条会跟着容器一起消失，玩家反而没得拖。
	// 例外：MoreCompany 那套把 container 直接指成滑条本体，那条就是唯一一条拉条，不能动。
	private static void AdaptSlider(Card card)
	{
		if (card == null || card.Local)
		{
			return;
		}
		RectTransform slider = card.Slider;
		RectTransform host = card.Slot;
		if ((Object)slider == (Object)null || (Object)host == (Object)null)
		{
			return;
		}
		if (!card.SliderDetached)
		{
			card.SliderHost = ((Transform)slider).parent;
			card.SliderDetached = true;
			((Transform)slider).SetParent((Transform)host, false);
		}
		else if ((Object)((Transform)slider).parent != (Object)host)
		{
			((Transform)slider).SetParent((Transform)host, false);
		}
		GameObject val = SliderVessel(card);
		if (val != null && (Object)val != (Object)((Component)slider).gameObject && val.activeSelf)
		{
			val.SetActive(false);
		}
		BindSlider(card);
	}

	// 切回 Vanilla 主题：滑条塞回原来的父级，容器按原版规则恢复（自己那条原版本来就不显示）。
	private static void ReleaseSlider(Card card)
	{
		if (card == null)
		{
			return;
		}
		// 先摘过渡器与写回滑条快照，避免通道在我们还原后再刷一遍主题色。
		ClearCardTransitions(card);
		RestoreSliderImages(card);
		RectTransform slider = card.Slider;
		if ((Object)slider != (Object)null)
		{
			if (card.SliderDetached && (Object)card.SliderHost != (Object)null)
			{
				((Transform)slider).SetParent(card.SliderHost, false);
			}
			card.SliderDetached = false;
			GameObject val = SliderVessel(card);
			if (val != null && (Object)val != (Object)((Component)slider).gameObject)
			{
				val.SetActive(!card.Local);
			}
		}
		card.SliderHost = null;
		card.SlotCache = -1;
	}

	// 找出这张卡对应的原版"音量拉条容器"。
	private static GameObject SliderVessel(Card card)
	{
		PlayerListSlot[] array = VoiceSlots();
		if (array == null)
		{
			return null;
		}
		int num = card.SlotCache;
		if (num < 0 || num >= array.Length || array[num] == null || (Object)array[num].volumeSlider != (Object)card.SliderComp)
		{
			num = SlotIndexOf(card.Slot, card.SliderComp);
			card.SlotCache = num;
		}
		if (num < 0 || num >= array.Length || array[num] == null)
		{
			return null;
		}
		return array[num].volumeSliderContainer;
	}

	// 给拉条挂音量监听：用户拖动 → 刷新等级 + 解除静音。
	// 只在"换了滑条对象"时补挂，避免每帧重复 AddListener 把回调堆成一大串。
	private static void BindSlider(Card card)
	{
		if (card == null)
		{
			return;
		}
		Slider slider = card.SliderComp;
		if ((Object)slider == (Object)null && (Object)card.Slider != (Object)null)
		{
			slider = (card.SliderComp = ((Component)card.Slider).GetComponentInChildren<Slider>(true));
		}
		if ((Object)slider == (Object)null || (Object)card.SliderBoundTo == (Object)slider)
		{
			return;
		}
		int num = SlotIndexOf(card.Slot, slider);
		if (num < 0 || num >= VoiceSlotMax)
		{
			return;
		}
		Slider captured = slider;
		int capturedIndex = num;
		slider.onValueChanged.AddListener((UnityAction<float>)((float value) => SetVoiceLevel(capturedIndex, captured)));
		card.SliderBoundTo = slider;
		card.SlotCache = num;
	}

	private static void SyncAvatar(Card card)
	{
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0029: Expected Obj, but got Unknown
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Expected Obj, but got Unknown
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0085: Expected Obj, but got Unknown
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_009c: Expected Obj, but got Unknown
		//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Expected Obj, but got Unknown
		//IL_00c3: Expected Obj, but got Unknown
		//IL_00de: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e9: Expected Obj, but got Unknown
		//IL_00f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0100: Expected Obj, but got Unknown
		//IL_00eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f0: Unknown result type (might be due to invalid IL or missing references)
		//IL_010a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0102: Unknown result type (might be due to invalid IL or missing references)
		//IL_0123: Unknown result type (might be due to invalid IL or missing references)
		//IL_0128: Unknown result type (might be due to invalid IL or missing references)
		//IL_010f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0137: Unknown result type (might be due to invalid IL or missing references)
		if (card != null && !((Object)card.Avatar == (Object)null))
		{
			Image profileImg = card.ProfileImg;
			ulong num = (card.SteamId = ReadSteamId(card.Slot));
			if (num != 0L)
			{
				SteamAvatar.Want(num);
			}
			Sprite val = ((num != 0L) ? SteamAvatar.Get(num) : null);
			Sprite val2;
			if ((Object)val != (Object)null)
			{
				val2 = val;
			}
			else if ((Object)card.ProfileSprite != (Object)null)
			{
				val2 = card.ProfileSprite;
			}
			else
			{
				val2 = (((Object)profileImg != (Object)null) ? profileImg.sprite : null);
			}
			if ((Object)card.Avatar.sprite != (Object)val2)
			{
				card.Avatar.sprite = val2;
			}
			// 属性有比较就不必每帧写：赋值会走一遍 Graphic 的脏标记判断。
			if (!card.Avatar.preserveAspect)
			{
				card.Avatar.preserveAspect = true;
			}
			Color val3;
			if ((Object)val != (Object)null)
			{
				val3 = Color.white;
			}
			else
			{
				val3 = (((Object)profileImg != (Object)null) ? ((Graphic)profileImg).color : Color.white);
			}
			val3.a = 1f;
			if (((Graphic)card.Avatar).color != val3)
			{
				((Graphic)card.Avatar).color = val3;
			}
		}
	}

	private static void PaintName(TMP_Text label)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_006a: Unknown result type (might be due to invalid IL or missing references)
		if (!((Object)label == (Object)null))
		{
			((Graphic)label).color = NameRed;  // 死亡名牌红，和死亡观战里那个名字同色
			label.fontStyle = (FontStyles)1;
			label.enableWordWrapping = false;
			label.overflowMode = (TextOverflowModes)1;
			label.alignment = (TextAlignmentOptions)513;
			label.enableAutoSizing = true;
			label.fontSizeMin = 11f;
			label.fontSizeMax = 22f;
			try
			{
				// 底板已经整块抹掉了，红字直接压在场景上，描边得加厚一点才不糊。
				label.outlineWidth = 0.18f;
				// 描边同样走令牌：用最深的表面色加深到高不透明，暗底上字才立得住。
				label.outlineColor = (Color32)ThemeUi.WithAlpha(ThemeUi.Tokens.SurfaceDim, 0.78f);
			}
			catch
			{
			}
		}
	}

	private static void PaintButton(RectTransform btn, TMP_Text label, Color color)
	{
		if ((Object)btn == (Object)null && (Object)label == (Object)null)
		{
			return;
		}
		if ((Object)btn != (Object)null)
		{
			Image component = ((Component)btn).GetComponent<Image>();
			if ((Object)component != (Object)null)
			{
				ApplyRound(component, color, RoundRadius.Sm);
			}
		}
		if ((Object)label != (Object)null)
		{
			// 按钮文案吃主题前景色：Classic 暖白、Minimal 裸橙，不再一律纯白。
			((Graphic)label).color = ButtonLabel;
			label.fontStyle = (FontStyles)1;
			label.enableWordWrapping = false;
			label.enableAutoSizing = true;
			label.fontSizeMin = 8f;
			label.fontSizeMax = 15f;
			label.alignment = (TextAlignmentOptions)514;
		}
	}

	private static void PaintMute(Card card)
	{
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Expected Obj, but got Unknown
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Expected Obj, but got Unknown
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Expected Obj, but got Unknown
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		if (card == null)
		{
			return;
		}
		// 谁是自己这件事要每帧重算：卡片是在进房间时就建好的，那会儿 StartOfRound
		// 可能还没把 localPlayerController 准备好，只算一次会永远认不出"我"。
		if ((Object)card.Slot != (Object)null)
		{
			// 槽位用"滑条引用反查"来认，名字尾号只当兜底 —— 静音错位过一次了。
			int numLocal = SlotIndexOf(card.Slot, card.SliderComp);
			card.Local = numLocal >= 0 && numLocal == LocalClientId();
			if (numLocal >= 0)
			{
				card.Muted = IsMuted(numLocal);
			}
		}
		if (card.Local)
		{
			// 自己这张：原版本来就没有音量条和静音键（听不到自己），摆出来只会被当成"点了没反应"。
			if ((Object)card.Mute != (Object)null && ((Component)card.Mute).gameObject.activeSelf)
			{
				((Component)card.Mute).gameObject.SetActive(false);
			}
			if ((Object)card.Slider != (Object)null && ((Component)card.Slider).gameObject.activeSelf)
			{
				((Component)card.Slider).gameObject.SetActive(false);
			}
			return;
		}
		bool flag = card.Muted;
		if ((Object)card.MuteImg != (Object)null)
		{
			// 静音键底色在"中性底 / 危险底"之间平滑切换，不再一帧硬切。
			Color val = (flag ? BtnRed : BtnIdle);
			if (card.MuteState == null)
			{
				card.MuteState = UiMotion.Attach((Graphic)card.MuteImg);
				((Graphic)card.MuteImg).color = val;
				card.MuteWant = val;
			}
			else if (card.MuteWant != val)
			{
				card.MuteWant = val;
				card.MuteState.SetColor(val, UiMotion.HoverDuration, MotionCurve.Standard);
			}
		}
		if ((Object)card.MuteLabel != (Object)null)
		{
			string text = (flag ? "UNMUTE" : "MUTE");
			if (card.MuteLabel.text != text)
			{
				card.MuteLabel.text = text;
			}
			((Graphic)card.MuteLabel).color = ButtonLabel;
			card.MuteLabel.fontStyle = (FontStyles)1;
			card.MuteLabel.enableWordWrapping = false;
			card.MuteLabel.enableAutoSizing = true;
			card.MuteLabel.fontSizeMin = 10f;
			card.MuteLabel.fontSizeMax = 16f;
			card.MuteLabel.alignment = (TextAlignmentOptions)514;
		}
		if ((Object)card.FillImg != (Object)null)
		{
			// 静音时填充条转暗红：不靠猜"到底静没静"，眼睛直接看出来。
			// 颜色走过渡通道，圆角与类型在 DressSlider 里已经定好，不再每帧重设。
			Color wantFill = (flag ? SliderFillMute : SliderFill);
			if (card.FillState == null)
			{
				card.FillState = UiMotion.Attach((Graphic)card.FillImg);
				((Graphic)card.FillImg).color = wantFill;
				card.FillWant = wantFill;
			}
			else if (card.FillWant != wantFill)
			{
				card.FillWant = wantFill;
				card.FillState.SetColor(wantFill, UiMotion.HoverDuration, MotionCurve.StandardDecelerate);
			}
		}
	}

	private static void PaintSelfMark(Card card)
	{
		// 一排卡片外观完全一致时，第一眼分不清哪个是自己；左下角竖一条橙色，位置固定、不抢戏。
		if (card == null || (Object)card.Slot == (Object)null)
		{
			return;
		}
		RectTransform val = card.SelfMark;
		if ((Object)val == (Object)null)
		{
			Transform val2 = ((Transform)card.Slot).Find("LethalMenuUISelfMark");
			val = (RectTransform)((val2 is RectTransform) ? val2 : null);
			if ((Object)val == (Object)null)
			{
				GameObject val3 = new GameObject("LethalMenuUISelfMark");
				val3.transform.SetParent((Transform)card.Slot, false);
				val = val3.AddComponent<RectTransform>();
				Image val4 = val3.AddComponent<Image>();
				((Graphic)val4).raycastTarget = false;
				ApplyRound(val4, ThemeUi.Accent, RoundRadius.Xs);
				((Transform)val).SetAsFirstSibling();
			}
			card.SelfMark = val;
		}
		bool flag = card.Local;
		if (((Component)val).gameObject.activeSelf != flag)
		{
			((Component)val).gameObject.SetActive(flag);
		}
		if (!flag)
		{
			return;
		}
		val.anchorMin = new Vector2(0f, 0.20f);
		val.anchorMax = new Vector2(0f, 0.80f);
		val.pivot = new Vector2(0.5f, 0.5f);
		val.sizeDelta = new Vector2(3f, 0f);
		val.anchoredPosition = new Vector2(4f, 0f);
	}

	private static void DressKickDialog(Transform list)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Expected Obj, but got Unknown
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Expected Obj, but got Unknown
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Expected Obj, but got Unknown
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Expected Obj, but got Unknown
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Expected Obj, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Expected Obj, but got Unknown
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Expected Obj, but got Unknown
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c5: Expected Obj, but got Unknown
		//IL_00e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ee: Expected Obj, but got Unknown
		//IL_0156: Unknown result type (might be due to invalid IL or missing references)
		//IL_0161: Expected Obj, but got Unknown
		//IL_0114: Unknown result type (might be due to invalid IL or missing references)
		//IL_011f: Expected Obj, but got Unknown
		//IL_018a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0195: Expected Obj, but got Unknown
		//IL_017e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01de: Expected Obj, but got Unknown
		//IL_01c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f1: Expected Obj, but got Unknown
		//IL_020d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0218: Expected Obj, but got Unknown
		//IL_0228: Unknown result type (might be due to invalid IL or missing references)
		//IL_0233: Expected Obj, but got Unknown
		//IL_0273: Unknown result type (might be due to invalid IL or missing references)
		//IL_027e: Expected Obj, but got Unknown
		//IL_0293: Unknown result type (might be due to invalid IL or missing references)
		//IL_029e: Expected Obj, but got Unknown
		//IL_02b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bf: Expected Obj, but got Unknown
		RectTransform val = FindDeep(list, "ConfirmKickPlayerPanel");
		if ((Object)val == (Object)null || !((Component)val).gameObject.activeInHierarchy)
		{
			return;
		}
		RectTransform val2 = FindDeep((Transform)val, "Panel");
		if ((Object)val2 == (Object)null)
		{
			return;
		}
		RectTransform val3 = FindDeep((Transform)val2, "NotificationText");
		RectTransform val4 = FindDeep((Transform)val2, "Confirm");
		RectTransform val5 = FindDeep((Transform)val2, "Deny");
		Transform val6 = ((Transform)val2).Find("Image");
		RectTransform val7 = (RectTransform)((val6 is RectTransform) ? val6 : null);
		SetPos(val2, 0f, 0f, 420f, 268f);
		if ((Object)val7 != (Object)null)
		{
			SetPos(val7, 0f, 0f, 424f, 272f);
		}
		if ((Object)val3 != (Object)null)
		{
			SetPos(val3, 0f, 66f, 360f, 58f);
			TMP_Text component = ((Component)val3).GetComponent<TMP_Text>();
			if ((Object)component != (Object)null)
			{
				component.enableAutoSizing = true;
				component.fontSizeMin = 16f;
				component.fontSizeMax = 26f;
				component.alignment = (TextAlignmentOptions)514;
				component.enableWordWrapping = true;
			}
		}
		if ((Object)val4 != (Object)null)
		{
			SetPos(val4, -104f, -72f, 190f, 48f);
			PaintDialogButton(val4, BtnRed);
		}
		if ((Object)val5 != (Object)null)
		{
			SetPos(val5, 104f, -72f, 190f, 48f);
			PaintDialogButton(val5, ThemeUi.Tokens.PlateIdle);
		}
		string text;
		if ((Object)val3 != (Object)null)
		{
			text = (((Object)((Component)val3).GetComponent<TMP_Text>() != (Object)null) ? "t" : "n");
		}
		else
		{
			text = "-";
		}
		string text2 = text + (((Object)val4 != (Object)null) ? "c" : "-") + (((Object)val5 != (Object)null) ? "d" : "-");
		if (_kickSig != text2)
		{
			_kickSig = text2;
			LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] 踢人弹窗已排版: 标题=" + ((Object)val3 != (Object)null) + " Kick=" + ((Object)val4 != (Object)null) + " Cancel=" + ((Object)val5 != (Object)null)));
		}
	}

	private static void PaintDialogButton(RectTransform btn, Color color)
	{
		if (!((Object)btn == (Object)null))
		{
			Image component = ((Component)btn).GetComponent<Image>();
			if ((Object)component != (Object)null)
			{
				ApplyRound(component, color, RoundRadius.Md);
			}
			TMP_Text componentInChildren = ((Component)btn).GetComponentInChildren<TMP_Text>(true);
			if ((Object)componentInChildren != (Object)null)
			{
				((Graphic)componentInChildren).color = ButtonLabel;
				componentInChildren.enableAutoSizing = true;
				componentInChildren.fontSizeMin = 12f;
				componentInChildren.fontSizeMax = 20f;
			}
		}
	}

	private static void SetPos(RectTransform rt, float x, float y, float w, float h)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		if (!((Object)rt == (Object)null))
		{
			Vector2 val = (rt.anchorMax = new Vector2(0.5f, 0.5f));
			Vector2 anchorMin = val;
			rt.anchorMin = anchorMin;
			rt.pivot = new Vector2(0.5f, 0.5f);
			rt.sizeDelta = new Vector2(w, h);
			rt.anchoredPosition = new Vector2(x, y);
		}
	}

	private static TMP_Text EnsureLabel(RectTransform parent, string name, string text, TMP_Text fontSrc)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected Obj, but got Unknown
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Expected Obj, but got Unknown
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Expected Obj, but got Unknown
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Expected Obj, but got Unknown
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ca: Expected Obj, but got Unknown
		//IL_0112: Unknown result type (might be due to invalid IL or missing references)
		//IL_0124: Unknown result type (might be due to invalid IL or missing references)
		//IL_012a: Expected Obj, but got Unknown
		if ((Object)parent == (Object)null)
		{
			return null;
		}
		Transform val = ((Transform)parent).Find(name);
		if ((Object)val != (Object)null)
		{
			TMP_Text component = ((Component)val).GetComponent<TMP_Text>();
			if ((Object)component != (Object)null)
			{
				component.text = text;
				return component;
			}
		}
		GameObject val2 = new GameObject(name);
		val2.transform.SetParent((Transform)parent, false);
		RectTransform val3 = val2.AddComponent<RectTransform>();
		val3.anchorMin = Vector2.zero;
		val3.anchorMax = Vector2.one;
		val3.offsetMin = Vector2.zero;
		val3.offsetMax = Vector2.zero;
		TextMeshProUGUI val4 = val2.AddComponent<TextMeshProUGUI>();
		if ((Object)fontSrc != (Object)null)
		{
			((TMP_Text)val4).font = fontSrc.font;
			((TMP_Text)val4).fontSharedMaterial = fontSrc.fontSharedMaterial;
		}
		if ((Object)((TMP_Text)val4).font == (Object)null)
		{
			((TMP_Text)val4).font = TMP_Settings.defaultFontAsset;
		}
		((TMP_Text)val4).text = text;
		((TMP_Text)val4).fontSize = 15f;
		((TMP_Text)val4).enableAutoSizing = true;
		((TMP_Text)val4).fontSizeMin = 8f;
		((TMP_Text)val4).fontSizeMax = 15f;
		((TMP_Text)val4).alignment = (TextAlignmentOptions)514;
		((Graphic)val4).color = ButtonLabel;
		((Graphic)val4).raycastTarget = false;
		return (TMP_Text)val4;
	}

	private static RectTransform FindDeep(Transform root, string name)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Expected Obj, but got Unknown
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Expected Obj, but got Unknown
		if ((Object)root == (Object)null)
		{
			return null;
		}
		if (((Object)root).name == name)
		{
			return (RectTransform)((root is RectTransform) ? root : null);
		}
		for (int i = 0; i < root.childCount; i++)
		{
			RectTransform val = FindDeep(root.GetChild(i), name);
			if ((Object)val != (Object)null)
			{
				return val;
			}
		}
		return null;
	}

	private static RectTransform FindPrefix(Transform root, string prefix)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Expected Obj, but got Unknown
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_006f: Expected Obj, but got Unknown
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Expected Obj, but got Unknown
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Expected Obj, but got Unknown
		if ((Object)root == (Object)null)
		{
			return null;
		}
		for (int i = 0; i < root.childCount; i++)
		{
			Transform child = root.GetChild(i);
			if ((Object)child == (Object)null)
			{
				continue;
			}
			if (((Object)child).name.StartsWith(prefix, StringComparison.Ordinal))
			{
				RectTransform val = (RectTransform)((child is RectTransform) ? child : null);
				if ((Object)val != (Object)null)
				{
					return val;
				}
			}
			RectTransform val2 = FindPrefix(child, prefix);
			if ((Object)val2 != (Object)null)
			{
				return val2;
			}
		}
		return null;
	}

	private static void DisableLayouts(Transform t)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Expected Obj, but got Unknown
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Expected Obj, but got Unknown
		if ((Object)t == (Object)null)
		{
			return;
		}
		LayoutGroup[] components = ((Component)t).GetComponents<LayoutGroup>();
		for (int i = 0; i < components.Length; i++)
		{
			if ((Object)components[i] != (Object)null && ((Behaviour)components[i]).enabled)
			{
				((Behaviour)components[i]).enabled = false;
			}
		}
		ContentSizeFitter component = ((Component)t).GetComponent<ContentSizeFitter>();
		if ((Object)component != (Object)null && ((Behaviour)component).enabled)
		{
			((Behaviour)component).enabled = false;
		}
	}

	private static TMP_Text FindDeepText(Transform root)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Expected Obj, but got Unknown
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Expected Obj, but got Unknown
		if ((Object)root == (Object)null)
		{
			return null;
		}
		TMP_Text component = ((Component)root).GetComponent<TMP_Text>();
		if ((Object)component != (Object)null)
		{
			return component;
		}
		for (int i = 0; i < root.childCount; i++)
		{
			TMP_Text val = FindDeepText(root.GetChild(i));
			if ((Object)val != (Object)null)
			{
				return val;
			}
		}
		return null;
	}

	private static ulong ReadSteamId(RectTransform slot)
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Expected Obj, but got Unknown
		Component val = SlotComponent(slot);
		string via = "";
		ulong num = 0uL;
		if ((Object)val != (Object)null)
		{
			num = ReadSteamIdFrom(val, out via);
		}
		else
		{
			via = "槽位上没有 PlayerListSlot";
		}
		if (num == 0L)
		{
			int num2 = SlotIndex(slot);
			if (num2 >= 0)
			{
				ulong num3 = ReadRoundSteamId(num2, out var via2);
				if (num3 != 0L)
				{
					num = num3;
					via = "allPlayerScripts[" + num2 + "]." + via2;
				}
			}
		}
		ReportSteamId(slot, val, num, via);
		return num;
	}

	private static ulong ReadSteamIdFrom(object target, out string via)
	{
		via = "";
		if (target == null)
		{
			via = "目标为空";
			return 0uL;
		}
		try
		{
			FieldInfo fieldInfo = SteamField(target.GetType());
			if (fieldInfo == null)
			{
				via = target.GetType().Name + " 里没有 playerSteamId";
				return 0uL;
			}
			object value = fieldInfo.GetValue(target);
			if (value == null)
			{
				via = fieldInfo.Name + "=null";
				return 0uL;
			}
			via = fieldInfo.Name;
			if (!(value is ulong result))
			{
				PropertyInfo property = value.GetType().GetProperty("Value");
				if (property != null)
				{
					object value2 = property.GetValue(value, null);
					if (value2 == null)
					{
						via = fieldInfo.Name + ".Value=null";
						return 0uL;
					}
					via = fieldInfo.Name + ".Value";
					return (value2 is ulong) ? ((ulong)value2) : Convert.ToUInt64(value2);
				}
				return Convert.ToUInt64(value);
			}
			return result;
		}
		catch (Exception ex)
		{
			via = "读取异常 " + ex.GetType().Name;
			return 0uL;
		}
	}

	private static ulong ReadRoundSteamId(int index, out string via)
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Expected Obj, but got Unknown
		via = "";
		try
		{
			StartOfRound instance = StartOfRound.Instance;
			if ((Object)instance == (Object)null || instance.allPlayerScripts == null)
			{
				return 0uL;
			}
			if (index < 0 || index >= instance.allPlayerScripts.Length)
			{
				return 0uL;
			}
			return ReadSteamIdFrom(instance.allPlayerScripts[index], out via);
		}
		catch
		{
			return 0uL;
		}
	}

	private static FieldInfo SteamField(Type type)
	{
		if (_steamFields.TryGetValue(type, out var value))
		{
			return value;
		}
		value = type.GetField("playerSteamId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (value == null)
		{
			FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			for (int i = 0; i < fields.Length; i++)
			{
				if (fields[i].Name.IndexOf("steamid", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					value = fields[i];
					break;
				}
			}
		}
		_steamFields[type] = value;
		return value;
	}

	private static int SlotIndex(RectTransform slot)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		if ((Object)slot == (Object)null)
		{
			return -1;
		}
		string name = ((Object)slot).name;
		int end = name.Length - 1;
		if (end < 0 || name[end] < '0' || name[end] > '9')
		{
			return -1;
		}
		// 自己按位算数字，避免每帧 Substring 造垃圾字符串（槽位名固定是 PlayerListSlotN 这种）。
		int idx = 0;
		int mul = 1;
		int pos = end;
		while (pos >= 0 && name[pos] >= '0' && name[pos] <= '9')
		{
			idx += (name[pos] - '0') * mul;
			mul *= 10;
			pos--;
		}
		if (mul > 100000)
		{
			return -1;
		}
		return idx;
	}

	private static void ReportSteamId(RectTransform slot, Component comp, ulong id, string via)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Expected Obj, but got Unknown
		if (!((Object)slot == (Object)null))
		{
			int instanceID = ((Object)slot).GetInstanceID();
			if (!_steamLast.TryGetValue(instanceID, out var value) || value != id)
			{
				_steamLast[instanceID] = id;
				LethalMenuUIPlugin.L.LogInfo((object)("[LethalMenuUI] 头像: " + ((Object)slot).name + " 组件=" + (((Object)comp != (Object)null) ? ((object)comp).GetType().Name : "无") + " SteamId=" + id + " 来源=" + (string.IsNullOrEmpty(via) ? "未知" : via)));
			}
		}
	}

	private static Component SlotComponent(RectTransform slot)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Expected Obj, but got Unknown
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Expected Obj, but got Unknown
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Expected Obj, but got Unknown
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Expected Obj, but got Unknown
		if ((Object)slot == (Object)null)
		{
			return null;
		}
		int instanceID = ((Object)slot).GetInstanceID();
		if (_slotComps.TryGetValue(instanceID, out var value) && (Object)value != (Object)null)
		{
			return value;
		}
		Component val = null;
		MonoBehaviour[] components = ((Component)slot).GetComponents<MonoBehaviour>();
		foreach (MonoBehaviour val2 in components)
		{
			if ((Object)val2 != (Object)null && ((object)val2).GetType().Name == "PlayerListSlot")
			{
				val = (Component)val2;
				break;
			}
		}
		_slotComps[instanceID] = val;
		return val;
	}

	static PlayerCardUi()
	{
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_00af: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0104: Unknown result type (might be due to invalid IL or missing references)
		//IL_0109: Unknown result type (might be due to invalid IL or missing references)
		//IL_0122: Unknown result type (might be due to invalid IL or missing references)
		//IL_0127: Unknown result type (might be due to invalid IL or missing references)
		//IL_0140: Unknown result type (might be due to invalid IL or missing references)
		//IL_0145: Unknown result type (might be due to invalid IL or missing references)
		//IL_015e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0163: Unknown result type (might be due to invalid IL or missing references)
		//IL_017c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Unknown result type (might be due to invalid IL or missing references)
		//IL_029b: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02db: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0300: Unknown result type (might be due to invalid IL or missing references)
		//IL_031b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0320: Unknown result type (might be due to invalid IL or missing references)
		//IL_033b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0340: Unknown result type (might be due to invalid IL or missing references)
		//IL_035b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0360: Unknown result type (might be due to invalid IL or missing references)
		//IL_037b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0380: Unknown result type (might be due to invalid IL or missing references)
		// 配色字段已在声明处改为按 ThemeUi 令牌取值的属性，这里只保留容器初始化。
		_cards = new Dictionary<int, Card>();
		_live = new List<Card>();
		_slots = new List<RectTransform>();
		_room = "";
		_kickSig = "";
		_steamFields = new Dictionary<Type, FieldInfo>();
		_steamLast = new Dictionary<int, ulong>();
		_slotComps = new Dictionary<int, Component>();
		_scrollTrace = new float[12];
	}
}
