using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JANOARG.Chartmaker.Constants;
using JANOARG.Chartmaker.Data.Chartmaker;
using JANOARG.Chartmaker.Data.Chartmaker.Actions;
using JANOARG.Chartmaker.UI;
using JANOARG.Chartmaker.UI.ContextMenu;
using JANOARG.Chartmaker.UI.Themeable;
using JANOARG.Chartmaker.UI.Themeable.ThemeableTypes;
using JANOARG.Chartmaker.UI.Timeline;
using JANOARG.Chartmaker.Utils;
using JANOARG.Shared.Data.ChartInfo;
using JANOARG.Shared.Utils;
using TMPro;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using FFTWindow = JANOARG.Chartmaker.Utils.FFTWindow;

namespace JANOARG.Chartmaker.Behaviors.Chartmaker
{
    public class TimelinePanel : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {

        #region Fields

        public static           TimelinePanel main;

        [Header("Data")]
        public TimelineMode CurrentMode;
        [Space]
        public Vector2 PeekRange;
        public Vector2 PeekLimit;
        [Space]
        public int ScrollOffset;
        public int            SeparationFactor;
        public LaneFilterMode LaneFilterMode;
        public float          VerticalScale;
        public float          VerticalOffset;
        public float          ResizeVelocity;

        [Header("Objects")]
        public Button StoryboardTab;
        [HideInInspector] public RectTransform StoryboardTabRect;
        public Button TimingTab;
        [HideInInspector] public RectTransform TimingTabRect;
        public Button LaneTab;
        [HideInInspector] public RectTransform LaneTabRect;
        public Button LaneStepTab;
        [HideInInspector] public RectTransform LaneStepTabRect;
        public Button HitObjectTab;
        [HideInInspector] public RectTransform HitObjectTabRect;
        [Space]
        public RectTransform CollapserTransform;
        public Button Collapser;
        [Space]
        public RectTransform TimeSliderHolder;
        public RectTransform CurrentTimeSlider;
        public RectTransform PeekRangeSlider;
        public RectTransform PeekStartSlider;
        public RectTransform PeekEndSlider;
        public RectTransform SongStartRect;
        public RectTransform SongEndRect;
        public RectTransform LaneStartRect;
        public RectTransform LaneEndRect;
        public RectTransform TicksHolder;
        public RectTransform ItemsHolder;
        public RectTransform TailsHolder;
        public RectTransform LabelsHolder;
        public RectTransform GraphsHolder;
        public RectTransform StoryboardEntryHolder;
        public RectTransform CurrentTimeTick;
        public RectTransform CurrentTimeConnector;
        public RectTransform SelectionRect;
        [Space]
        public RawImage TicksImage;
        [Space]
        public RawImage WaveformImage;
        public RawImage DensityGraphImage;
        [Space]
        public Scrollbar VerticalScrollbar;
        public GameObject  Blocker;
        public TMP_Text    BlockerLabel;
        public CanvasGroup CurrentTimeCoonectorGroup;
        public CanvasGroup PeekSliderGroup;
        public CanvasGroup BlockerTextGroup;
        [Space]
        public Button UndoButton;
        public Button        RedoButton;
        public RectTransform EditHistoryHolder;
        public CanvasGroup   UndoButtonGroup;
        public CanvasGroup   RedoButtonGroup;
        public TMP_Text      ActionsBehindCounter;
        public TMP_Text      ActionsAheadCounter;
        [Space]
        public Button CutButton;
        public Button      CopyButton;
        public Button      PasteButton;
        public CanvasGroup CutButtonGroup;
        public CanvasGroup CopyButtonGroup;
        public CanvasGroup PasteButtonGroup;
        [Space]
        public GameObject LaneOptionsHolder;
        public GameObject HitObjectOptionsHolder;
        [Space]
        public TimelineOptionsPanel Options;

        [Space]
        public TimelineItem Previewer;
        public TimelineItem PreviewerTail;

        [Header("Samples")]
        public TimelineTick TickSample;
        [HideInInspector] public List<TimelineTick> Ticks;
        public TimelineItem ItemSample;
        [HideInInspector] public List<TimelineItem> Items;
        public Image ItemTailSample;
        [HideInInspector] public List<Image> ItemTails;
        // Index-aligned with ItemTails, resolved lazily so a pool entry that outlives a reload still finds its dragger
        readonly List<TimelineItemTailHandle> ItemTailHandles = new();
        public TMP_Text LabelSample;
        [HideInInspector] public List<TMP_Text> Labels;
        public LineGraph GraphSample;
        [HideInInspector] public List<LineGraph> Graphs;
    
        public TMP_Text StoryboardEntrySample;
        public Material StoryboardEntryMaterial;
        public Material WaveformMaterial;
        
        [HideInInspector] public List<TMP_Text> StoryboardEntries;

        [HideInInspector] [SerializeField] private TMP_Text StoryboardText;
    
        [Header("Icons")]
        public Sprite LineIcon;
        public Sprite BehindIcon;
        public Sprite NormalHitIcon;
        public Sprite CatchHitIcon;

        public int TimelineHeight { get; private set; } = 8;
        int          TimelineRestoreHeight = 8;
        int          ItemHeight            = 0;
        bool         lastPlayed;
        public IList DraggingItem;
        float        DraggingItemOffset;

        IList DraggingDuration;      // Items being resized by their tail dragger
        float DragDurationFloor;     // Shortest length in the selection, how far the whole drag can shrink
        float DragDurationCeiling;   // Storyboard: room to the nearest neighbour, how far the whole drag can grow
        float DragDurationAnchor;    // Beat the grabbed tail ended on, the point the pointer is snapping that end to
        ChartmakerCompositeAction DragDurationAction; // This gesture's entry, rewritten as it moves
        float DragDurationValue;                      // What that entry currently says, for the no-op check

        // Vertical item dragging is previewed while the pointer moves and only committed on release,
        // so the underlying data stays untouched until the gesture is known to be valid.
        int   DragRowDelta;        // Storyboard: attribute rows the selection is offset by
        float DragPositionDelta;   // Hit objects: lane position the selection is offset by
        bool  DragVerticalBlocked; // Storyboard: previewed rows collide, so the drop is refused
        

        #endregion
        
        #region Shader lookup caches
        
        private static readonly int OutlineColor      = Shader.PropertyToID("_OutlineColor");
        
        private static readonly int WaveformChannels  = Shader.PropertyToID("_Channels");
        private static readonly int WaveformThickness = Shader.PropertyToID("_Thickness");
        private static readonly int WaveformDarkAlpha = Shader.PropertyToID("_DarkAlpha");
        
        private static readonly int DensityGraphCull   = Shader.PropertyToID("_Cull");
        private static readonly int DensityGraphZWrite = Shader.PropertyToID("_ZWrite");
        private static readonly int DensityGraphZTest  = Shader.PropertyToID("_ZTest");
        
        #endregion
        
        #region Unity Events

        public void Awake()
        {
            main = this;
        }

        public void Start()
        {
            EnsureSoftStartTint();
            UpdateTabs();
            UpdateScrollbar();
            Options.OnEnable();
            UpdateTimeline(true);
        }

        // A fainter companion to the "Song Start" tint, covering the soft-limit stretch from the
        // hard limit (PreSongLimit) up to the audio start. It is cloned from the hard tint at
        // runtime so it picks up that tint's border and layout, and it takes its own theme colour
        // so the soft limit reads as a uniform band with a hard edge rather than a fade.
        RectTransform _SoftStartRect;

        void EnsureSoftStartTint()
        {
            if (_SoftStartRect || !SongStartRect) return;

            _SoftStartRect = Instantiate(SongStartRect, SongStartRect.parent);
            _SoftStartRect.name = "Song Start Soft";
            _SoftStartRect.SetSiblingIndex(SongStartRect.GetSiblingIndex() + 1);

            if (_SoftStartRect.TryGetComponent(out GraphicThemeable themeable))
            {
                themeable.ID = "TimelineBackgroundStartSoft";
                themeable.SetColors();
            }
        }

        public void UpdatePeekLimit()
        {
            PeekLimit.x = Chartmaker.PreSongLimit;
            PeekLimit.y = Chartmaker.main.CurrentSong.Clip.length + 5;
        }

        public void Update()
        {
            if (Chartmaker.main.RenderInProgress) return;

            Vector2 limit = new(
                    Mathf.Min(PeekRange.x, PeekLimit.x),
                    Mathf.Max(PeekRange.y, PeekLimit.y)
                );

                float time = Chartmaker.main.SongTime;

                if (isDragged && (int)dragMode % 2 == 1 && dragMode != TimelineDragMode.TimelineDrag)
                {
                    float density = (PeekRange.y - PeekRange.x) / TicksHolder.rect.width;
                    float offset = 0;

                    if (dragEnd.x < 50)
                        offset = -Mathf.Pow(50 - dragEnd.x, 2f) * density;
                
                    if (dragEnd.x > TicksHolder.rect.width - 50)
                        offset = Mathf.Pow(dragEnd.x - TicksHolder.rect.width + 50, 2f) * density;
                
                    if (offset != 0)
                    {
                        offset = Mathf.Clamp(offset * Time.deltaTime, limit.x - PeekRange.x, limit.y - PeekRange.y);
                        PeekRange.x += offset;
                        PeekRange.y += offset;
                        OnDrag(lastDrag);
                    }
                } 
                else if (Options.FollowSeekLine && Chartmaker.main.IsPlaying)
                {
                    float mid = (PeekRange.x + PeekRange.y) / 2;
                    float offset = Mathf.Clamp(time - mid, limit.x - PeekRange.x, limit.y - PeekRange.y);
               
                    PeekRange.x += offset;
                    PeekRange.y += offset;
                }

                CurrentTimeSlider.anchorMin = CurrentTimeSlider.anchorMax
                    = new(Mathf.InverseLerp(limit.x, limit.y, time), .5f);
                PeekStartSlider.anchorMin = PeekStartSlider.anchorMax = PeekRangeSlider.anchorMin
                    = new(Mathf.InverseLerp(limit.x, limit.y, PeekRange.x), .5f);
                PeekEndSlider.anchorMin = PeekEndSlider.anchorMax = PeekRangeSlider.anchorMax
                    = new(Mathf.InverseLerp(limit.x, limit.y, PeekRange.y), .5f);
                
                if (Mathf.Approximately(PeekRange.x, PeekRange.y))
                {
                    CurrentTimeTick.anchorMin = new(-1, 0);
                    CurrentTimeTick.anchorMax = new(-1, 1);
                    CurrentTimeConnector.anchorMin = new(-1, 0);
                    CurrentTimeConnector.anchorMax = new(-1, 0);
                }
                else
                {
                    float timePos = Mathf.Clamp(InverseLerpUnclamped(PeekRange.x, PeekRange.y, time), -1, 2);
                    float timeCOffset = 40 / TimeSliderHolder.rect.width;
                    float timeCPos = InverseLerpUnclamped(limit.x, limit.y, time) / (1 + timeCOffset) + timeCOffset / 2;

                    CurrentTimeTick.anchorMin = new(timePos, 0);
                    CurrentTimeTick.anchorMax = new(timePos, 1);
                
                    CurrentTimeConnector.anchorMin = new(Mathf.Min(timePos, timeCPos), 0);
                    CurrentTimeConnector.anchorMax = new(Mathf.Max(timePos, timeCPos), 0);
                }
                
                // Upload completed bake result to GPU on the main thread
                if (_BakeReady && _BakeDstTexture != null)
                {
                    _BakeReady = false;
                    _BakeDstTexture.SetPixels(_BakeResultBuffer);
                    _BakeDstTexture.Apply(false, false);
                    // Destroy old texture and swap in the freshly baked one
                    if (WaveformImage.texture != _BakeDstTexture)
                    {
                        Destroy(WaveformImage.texture);
                        WaveformImage.texture = _BakeDstTexture;
                    }
                    _BakeDstTexture = null;
                }

                if (_tickBakeReady && _tickBakeDstTexture != null)
                {
                    _tickBakeReady = false;
                    _tickBakeDstTexture.SetPixels(_tickBakeResultBuffer);
                    _tickBakeDstTexture.Apply(false, false);
                    if (TicksImage.texture != _tickBakeDstTexture)
                    {
                        Destroy(TicksImage.texture);
                        TicksImage.texture = _tickBakeDstTexture;
                    }
                    TicksImage.uvRect = _tickBakeUVRect;
                    _tickBakeDstTexture = null;
                }

                UpdateTimeline();
        }

        #endregion

        #region Tabs

        public void EventCollapsible()
        {
            if (TimelineHeight <= 0)
                Restore();
            else
                Collapse();
        }
        
        public void UpdateTabs()
        {

            TimingTab.gameObject.SetActive(HierarchyPanel.main.CurrentMode == HierarchyMode.PlayableSong);
            TimingTab.interactable = TimelineHeight <= 0 || CurrentMode != TimelineMode.Timing;
        
            StoryboardTab.gameObject.SetActive(HierarchyPanel.main.CurrentMode == HierarchyMode.Chart);
            StoryboardTab.interactable = TimelineHeight <= 0 || CurrentMode != TimelineMode.Storyboard;
        
            LaneTab.gameObject.SetActive(HierarchyPanel.main.CurrentMode == HierarchyMode.Chart);
            LaneTab.interactable = TimelineHeight <= 0 || CurrentMode != TimelineMode.Lanes;
        
            LaneStepTab.gameObject.SetActive(HierarchyPanel.main.CurrentMode == HierarchyMode.Chart && InspectorPanel.main.CurrentHierarchyObject is Lane);
            LaneStepTab.interactable = TimelineHeight <= 0 || CurrentMode != TimelineMode.LaneSteps;
        
            HitObjectTab.gameObject.SetActive(HierarchyPanel.main.CurrentMode == HierarchyMode.Chart && InspectorPanel.main.CurrentHierarchyObject is Lane);
            HitObjectTab.interactable = TimelineHeight <= 0 || CurrentMode != TimelineMode.HitObjects;

            switch (CurrentMode)
            {
                case TimelineMode.Timing:
                    CollapserTransform.anchoredPosition = TimingTabRect.anchoredPosition;
                    break;
                case TimelineMode.Storyboard:
                    CollapserTransform.anchoredPosition = StoryboardTabRect.anchoredPosition;
                    break;
                case TimelineMode.Lanes:
                    CollapserTransform.anchoredPosition = LaneTabRect.anchoredPosition;
                    break;
                case TimelineMode.LaneSteps:
                    CollapserTransform.anchoredPosition = LaneStepTabRect.anchoredPosition;
                    break;
                case TimelineMode.HitObjects:
                    CollapserTransform.anchoredPosition = HitObjectTabRect.anchoredPosition;
                    break;
            }
            Collapser.gameObject.SetActive(TimelineHeight > 0);
            Collapser.interactable = TimelineHeight > 0;
        
            LaneOptionsHolder.SetActive(CurrentMode == TimelineMode.Lanes);
            HitObjectOptionsHolder.SetActive(CurrentMode == TimelineMode.HitObjects);

            PickerPanel.main.UpdateButtons();
        }

        public void SetTabMode(int mode) => SetTabMode((TimelineMode)mode);

        public void SetTabMode(TimelineMode mode)
        {
            CurrentMode = mode;
            
            if (TimelineRestoreHeight != TimelineHeight) 
            {
                ResizeTimeline(TimelineRestoreHeight * 24 + 80);
            }
            else 
            {
                UpdateTabs();
                UpdateItems();
            }

        }

        #endregion

        #region Update Timeline

        public void UpdateTimeline(bool forced = false)
        {
            if (
                    _DensityGraphDirtyTimer <= 0 
                        && DensityGraphImage.texture 
                        && DensityGraphImage.texture.width != (int)DensityGraphImage.rectTransform.rect.width
                )
            {
                // If I comment this line the waveform discards when resized 
                // in the Unity editor (desired behavior) but not in the build
                // TODO research
                DiscardWaveform();
                SetDensityGraphDirty(0.1f);
            }

            if (lastLimit != PeekRange || lastPlayed != Chartmaker.main.IsPlaying || forced)
            {
                _RangeMoved = lastLimit != PeekRange;
                lastLimit = PeekRange;
                lastPlayed = Chartmaker.main.IsPlaying;
                Metronome metronome = Chartmaker.main.CurrentSong.Timing;

                UpdateTickTexture(metronome);

                // Update border rects
                SongStartRect.anchorMax = new (
                    Mathf.InverseLerp(PeekRange.x, PeekRange.y, Chartmaker.PreSongLimit), 
                    SongStartRect.anchorMax.y
                );
                SongEndRect.anchorMin = new (
                    Mathf.InverseLerp(PeekRange.x, PeekRange.y, Chartmaker.main.CurrentSong.Clip.length), 
                    SongEndRect.anchorMin.y
                );

                // The soft-limit tint fills the gap the hard tint leaves behind.
                if (_SoftStartRect)
                {
                    float hardLimit = Mathf.InverseLerp(PeekRange.x, PeekRange.y, Chartmaker.PreSongLimit);

                    _SoftStartRect.anchorMin = new (hardLimit, 0);
                    _SoftStartRect.anchorMax = new (Mathf.InverseLerp(PeekRange.x, PeekRange.y, 0), 1);
                }

                UpdateItems();
                UpdateWaveform();
            }
            else if (_WaveTimeouted)
            {
                UpdateWaveform();
            }

            if (_DensityGraphDirty)
            {
                _DensityGraphDirtyTimer -= Time.deltaTime;
                if (_DensityGraphDirtyTimer <= 0)
                {
                    UpdateDensityGraph();
                }
            }
        }

        #endregion

        #region Object Pool
        TimelineItem GetTimelineItem(int index)
        {
            TimelineItem item;
        
            if (Items.Count <= index)
                Items.Add(item = Instantiate(ItemSample, ItemsHolder));
            else
            {
                item = Items[index];
                if (!item.gameObject.activeSelf)
                    item.gameObject.SetActive(true);
            }
        
            return item;
        }
        Image GetItemTail(int index)
        {
            // Special case for previewer
            if (index == -3280)
                return Instantiate(ItemTailSample, TailsHolder);

            Image item;

            if (ItemTails.Count <= index)
                ItemTails.Add(item = Instantiate(ItemTailSample, TailsHolder));
            else
            {
                item = ItemTails[index];
                if (!item.gameObject.activeSelf)
                    item.gameObject.SetActive(true);
            }

            // Padded against the index asked for rather than the pool's length, so the list stays addressable
            // whichever index a caller reaches for instead of relying on them arriving in order
            while (ItemTailHandles.Count <= index)
                ItemTailHandles.Add(null);
            ItemTailHandles[index] ??= item.GetComponentInChildren<TimelineItemTailHandle>(true);

            // Ownership is dropped on every fetch, so only the pass that claims a tail this frame can drag it
            if (ItemTailHandles[index])
                ItemTailHandles[index].Item = null;

            // Tails are pooled across every mode, and only the storyboard pass sets a colour, so one left tinted
            // by a refused drag would carry that tint into whichever pass claims it next
            item.color = ItemTailSample.color;

            return item;
        }
        TMP_Text GetItemLabel(int index)
        {
            TMP_Text item;
        
            if (Labels.Count <= index)
            {
                Labels.Add(item = Instantiate(LabelSample, LabelsHolder));
                // Labels stretch across the tail they annotate, so a raycasting one covers the tail's dragger
                item.raycastTarget = false;
            }
            else
            {
                item = Labels[index];
                if (!item.gameObject.activeSelf)
                    item.gameObject.SetActive(true);
            }
        
            return item;
        }
        LineGraph GetItemGraph(int index)
        {
            LineGraph item;
        
            if (Graphs.Count <= index)
            {
                Graphs.Add(item = Instantiate(GraphSample, GraphsHolder));
                // Same as the labels: the curve spans its timestamp's tail, dragger included
                item.raycastTarget = false;
            }
            else
            {
                item = Graphs[index];
                if (!item.gameObject.activeSelf)
                    item.gameObject.SetActive(true);
            }
        
            return item;
        }
        TMP_Text GetStoryboardEntry(int index)
        {
            TMP_Text item;
        
            if (StoryboardEntries.Count <= index)
                StoryboardEntries.Add(item = Instantiate(StoryboardEntrySample, StoryboardEntryHolder));
            else
            {
                item = StoryboardEntries[index];
                if (!item.gameObject.activeSelf)
                    item.gameObject.SetActive(true);
            }
        
            return item;
        }

        #endregion

        #region Items

        public void UpdateItems()
        {
            if (TimelineHeight <= 0)
                    return;

            int count = 0, tailCount = 0, labelCount = 0, graphCount = 0, sbcount = 0;
            Metronome metronome = Chartmaker.main.CurrentSong.Timing;
        
            float density = (PeekRange.y - PeekRange.x) / TicksHolder.rect.width;
            List<float> times = new();

            Blocker.SetActive(false);

            TimelineItem AddItem(object obj, float time)
            {
                var item = GetTimelineItem(count);
            
                RectTransform rt = (RectTransform)item.transform;
                rt.anchorMin = rt.anchorMax = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, time), 1);
            
                item.SetItem(obj);
                item.Icon.sprite = LineIcon;
            
                count++;
                return item;
            }
            int AddTime(float time, float size = 24)
            {
                int pos;
                size *= density;

                for (pos = 0; pos < times.Count; pos++)
                    if (times[pos] < time - size) break;

                if (pos < times.Count) 
                    times[pos] = time;
                else
                    times.Add(time);

                return pos;
            }
            TimelineItem AddItemNormal(object obj, float time, float size = 20)
            {
                TimelineItem item = null;
                int pos = AddTime(time, size + 2) - ScrollOffset;
                float dOffset = size * density / 2;
                if (time >= PeekRange.x - dOffset && time <= PeekRange.y + dOffset && pos >= -1 && pos < TimelineHeight + 1)
                {
                    item = AddItem(obj, time);
                    RectTransform rt = (RectTransform)item.transform;
                    rt.anchoredPosition = new(0, -24 * pos - 6);
                    rt.sizeDelta = new(size, 20);
                }
                return item;
            }
            TMP_Text AddLabel(string text)
            {
                var label = GetItemLabel(labelCount);
                label.text = text;
                label.overflowMode = TextOverflowModes.Truncate;
                label.alignment = TextAlignmentOptions.CaplineLeft;
                return label;
            }


            
            if (Mathf.Approximately(PeekRange.x, PeekRange.y))
            {
                /* Do nothing */
            }
            else switch (CurrentMode)
            {
                case TimelineMode.Storyboard when InspectorPanel.main.CurrentObject is Storyboardable thing:
                {
                    TimestampType[] types = (TimestampType[])thing.timestampTypes;
                    Storyboard storyboard = thing.Storyboard;

                    StoryboardEntryMaterial.SetColor(OutlineColor, Themer.main.Keys["Background0"] + new Color(0, 0, 0, 1));

                    for (int a = 0; a < types.Length; a++)
                    {
                        int index = a - ScrollOffset;
                        times.Add(0);
                        if (index >= 0 && a - ScrollOffset < TimelineHeight)
                        {
                            TMP_Text label = GetStoryboardEntry(index);
                            RectTransform rt = label.rectTransform;
                        
                            label.text = types[a].Name;
                            rt.anchoredPosition = new(0, -24 * index - 5);
                        
                            sbcount++;
                        }
                    }

                    float dOffset = 4 * density;
                    foreach (Timestamp timestamp in storyboard.Timestamps)
                    {
                        float time = metronome.ToSeconds(timestamp.Offset);
                        float timeEndPoint = metronome.ToSeconds(timestamp.Offset + timestamp.Duration);
                        if (timeEndPoint < PeekRange.x - dOffset || time > PeekRange.y + dOffset)
                            continue;

                        // Drawn even when it has collapsed to nothing: the dragger lives on this game object, and
                        // dropping the tail from the frame deactivates it mid-gesture, so the press that is holding
                        // it never gets its release
                        bool isResizedTimestamp = DraggingDuration != null && DraggingDuration.Contains(timestamp);

                        int sourceRow = Array.FindIndex(types, x => x.ID == timestamp.ID);
                        bool isDraggedTimestamp = DragRowDelta != 0 && DraggingItem != null && DraggingItem.Contains(timestamp);

                        float index = (isDraggedTimestamp
                            ? Math.Clamp(sourceRow + DragRowDelta, 0, types.Length - 1)
                            : sourceRow) - ScrollOffset;
                        if (index < -1 || index >= TimelineHeight + 1)
                            continue;

                        float posX = InverseLerpUnclamped(PeekRange.x, PeekRange.y, time);
                        Image tail;
                        if (!Mathf.Approximately(time, timeEndPoint) || isResizedTimestamp)
                        {
                            tail = GetItemTail(tailCount);
                            // Tails are pooled, so the colour has to be restored every frame, not only when tinting
                            tail.color = isDraggedTimestamp && DragVerticalBlocked
                                ? Themer.main.Keys["DangerHighlighted"] : ItemTailSample.color;
                            RectTransform tailRectTransform = tail.rectTransform;
                            tailRectTransform.anchorMin = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, time), 1);
                            tailRectTransform.anchorMax = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, timeEndPoint), 1);
                            tailRectTransform.anchoredPosition = new(0, -24 * index - 6);
                            tailRectTransform.sizeDelta = new(0, 20);
                        
                            posX = Mathf.Max(posX, Mathf.Min(8 / ItemsHolder.rect.width, Mathf.Max(tailRectTransform ? tailRectTransform.anchorMax.x - 4 / ItemsHolder.rect.width : posX, posX)));

                            if (ItemTailHandles[tailCount])
                                ItemTailHandles[tailCount].Item = timestamp;

                            tailCount++;

                            TMP_Text endLabel = AddLabel("");
                            endLabel.alignment = TextAlignmentOptions.CaplineRight;
                        
                            RectTransform labelRectTransform = endLabel.rectTransform;
                            labelRectTransform.anchorMin = tailRectTransform.anchorMin;
                            labelRectTransform.anchorMax = tailRectTransform.anchorMax;
                            labelRectTransform.anchoredPosition = new(0, -24 * index - 5);
                            labelCount++;

                            TMP_Text startLabel = null;

                            if (timeEndPoint - time > 8 * density) 
                            {
                                var graph = GetItemGraph(graphCount);
                            
                                graph.rectTransform.anchorMin = tailRectTransform.anchorMin;
                                graph.rectTransform.anchorMax = tailRectTransform.anchorMax;
                                graph.rectTransform.anchoredPosition = tailRectTransform.anchoredPosition;
                                graph.rectTransform.sizeDelta = tailRectTransform.sizeDelta;
                            
                                graph.Values = GetEaseGraphValues(timestamp.Easing);
                            
                                graphCount++;
                            }
                            if (!float.IsNaN(timestamp.From))
                            {

                                startLabel = AddLabel("");
                            
                                RectTransform startLabelRectTransform = startLabel.rectTransform;
                                startLabelRectTransform.anchorMin = tailRectTransform.anchorMin;
                                startLabelRectTransform.anchorMax = tailRectTransform.anchorMax;
                                startLabelRectTransform.anchoredPosition = new(0, -24 * index - 5);
                                labelCount++;
                            }

                            if (startLabel)
                                NumberLabelTest(timestamp.From, startLabel, timestamp.Target, endLabel, labelRectTransform.rect.width - startLabel.margin.x * 2.5f);
                            else 
                                NumberLabelTest(timestamp.Target, endLabel, labelRectTransform.rect.width - endLabel.margin.x * 3f);
                        
                            if (string.IsNullOrEmpty(endLabel.text)) 
                                labelCount -= startLabel 
                                    ? 2 : 1;
                        }
                        else 
                        {

                            TMP_Text endLabel = AddLabel(timestamp.Target.ToString("0.##"));
                            endLabel.alignment = TextAlignmentOptions.CaplineRight;
                            endLabel.overflowMode = TextOverflowModes.Overflow;
                        
                            RectTransform labelRectTransform = endLabel.rectTransform;
                            labelRectTransform.anchorMax = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, time), 1);
                            labelRectTransform.anchorMin = labelRectTransform.anchorMax - new Vector2(1, 0);
                            labelRectTransform.anchoredPosition = new(0, -24 * index - 5);
                            labelCount++;
                        }

                        var item = GetTimelineItem(count);
                        item.Icon.sprite = LineIcon;
                    
                        RectTransform itemRectTransform = (RectTransform)item.transform;
                        itemRectTransform.anchorMin = itemRectTransform.anchorMax = new (posX, 1);
                        itemRectTransform.anchoredPosition = new(0, -24 * index - 6);
                        itemRectTransform.sizeDelta = new(6, 20);
                        item.SetItem(timestamp);

                        count++;
                    }

                    break;
                }
            
                case TimelineMode.Storyboard when InspectorPanel.main.CurrentObject is IList:
                    Blocker.SetActive(true);
                    BlockerLabel.text = "Storyboard editing of multiple objects is not supported.";

                    break;
                case TimelineMode.Storyboard when InspectorPanel.main.CurrentObject == null:
                    Blocker.SetActive(true);
                    BlockerLabel.text = "No object selected - Please select an object first to view its Storyboard.";

                    break;
                case TimelineMode.Storyboard:
                    Blocker.SetActive(true);
                    BlockerLabel.text = "This object is not storyboardable.";

                    break;
                case TimelineMode.Timing:
                {
                    if (Chartmaker.main.CurrentSong?.Timing.Stops == null)
                        return;
                
                    foreach (BPMStop stop in Chartmaker.main.CurrentSong?.Timing.Stops!)
                        AddItemNormal(stop, stop.Offset);

                    break;
                }
                case TimelineMode.Lanes when Chartmaker.main.CurrentChart?.Lanes != null:
                {
                    float dOffset = 11 * density;

                    List<Lane> lanes = GetLanesInTimeline();

                    if (lanes.Count == 0 && Chartmaker.main.CurrentChart.Lanes.Count > 0)
                    {
                        Blocker.SetActive(true);
                        BlockerLabel.text = 
                            "Your Lane filter settings are filtering all Lanes in your Chart."
                            + "\nTry adjusting your Lane filter settings.";
                    }
                    else foreach (Lane lane in lanes)
                    {
                        float time = metronome.ToSeconds(lane.LaneSteps[0].Offset);
                        float timeEndPoint = metronome.ToSeconds(lane.LaneSteps[^1].Offset);

                        int zPosition = AddTime(time, 24) - ScrollOffset;
                        times[zPosition + ScrollOffset] = Mathf.Max(time, timeEndPoint - 7 * density);

                        if (zPosition < -1 || zPosition >= TimelineHeight + 1) 
                            continue;
                        if (timeEndPoint < PeekRange.x - dOffset || time > PeekRange.y + dOffset) 
                            continue;

                        for (int a = 1; a < lane.LaneSteps.Count; a++)
                        {
                            LaneStep step = lane.LaneSteps[a];
                            float stepTime = metronome.ToSeconds(step.Offset);
                           
                            if (stepTime < PeekRange.x - dOffset || stepTime > PeekRange.y + dOffset)
                                continue;

                            float spritePositionX = InverseLerpUnclamped(PeekRange.x, PeekRange.y, stepTime);
                          
                            var spriteItem = GetTimelineItem(count);
                            
                            spriteItem.Icon.sprite = LineIcon;
                            
                            RectTransform spriteRectTransform = (RectTransform)spriteItem.transform;
                            
                            spriteRectTransform.anchorMin = spriteRectTransform.anchorMax = new (spritePositionX, 1);
                            spriteRectTransform.anchoredPosition = new(0, -24 * zPosition - 6);
                            spriteRectTransform.sizeDelta = new(6, 20);
                            
                            spriteItem.SetItem(step, lane);
                        
                            count++;
                        }

                        float positionX = InverseLerpUnclamped(PeekRange.x, PeekRange.y, time);
                        float posX2 = positionX;
                        if (!Mathf.Approximately(time, timeEndPoint))
                        {
                            var tail = GetItemTail(tailCount);
                            RectTransform tailRectTransform = tail.rectTransform;
                            tailRectTransform.anchorMin = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, time), 1);
                            tailRectTransform.anchorMax = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, timeEndPoint), 1);
                            tailRectTransform.anchoredPosition = new(0, -24 * zPosition - 6);
                            tailRectTransform.sizeDelta = new(0, 20);
                            positionX = Mathf.Max(positionX, Mathf.Min(15 / ItemsHolder.rect.width, Mathf.Max(tailRectTransform ? tailRectTransform.anchorMax.x - 16 / ItemsHolder.rect.width : positionX, positionX)));
                            tailCount++;

                            if (!String.IsNullOrWhiteSpace(lane.Name))
                            {
                                TMP_Text label = AddLabel(lane.Name);
                                label.overflowMode = TextOverflowModes.Ellipsis;
                                RectTransform labelRectTransform = label.rectTransform;
                                labelRectTransform.anchorMin = new (Math.Max(15 / TicksHolder.rect.width, tailRectTransform.anchorMin.x), 1);
                                labelRectTransform.anchorMax = tailRectTransform.anchorMax;
                                labelRectTransform.anchoredPosition = new(8, -24 * zPosition - 5);
                                labelCount++;
                            }
                        }

                        var item = GetTimelineItem(count);
                        item.Icon.sprite = !Mathf.Approximately(positionX, posX2)
                            ? BehindIcon : LineIcon;
                    
                        RectTransform rt = (RectTransform)item.transform;
                        rt.anchorMin = rt.anchorMax = new (positionX, 1);
                        rt.anchoredPosition = new(0, -24 * zPosition - 6);
                        rt.sizeDelta = new(20, 20);
                    
                        item.SetItem(lane);
                    
                        count++;
                    }

                    break;
                }
                case TimelineMode.Lanes:
                    Blocker.SetActive(true);
                    BlockerLabel.text = "No chart loaded - Load a chart first to view its Lanes.";
                    break;
                case TimelineMode.LaneSteps when InspectorPanel.main.CurrentHierarchyObject is Lane lane:
                {
                    foreach (LaneStep step in lane.LaneSteps)
                        AddItemNormal(step, metronome.ToSeconds(step.Offset));
                    break;
                }
                case TimelineMode.LaneSteps:
                    Blocker.SetActive(true);
                    BlockerLabel.text = "No lane selected - Select a lane first to view its Lane Steps.";
                    break;
                case TimelineMode.HitObjects when InspectorPanel.main.CurrentHierarchyObject is Lane lane:
                {
                    float height = ItemsHolder.rect.height - 8;
                    float dOffset = 4 * density;

                    float vpStart = .5f - VerticalScale * .5f + VerticalOffset;
                    float vpEnd = .5f + VerticalScale * .5f + VerticalOffset;

                    foreach (HitObject hit in lane.Objects)
                    {
                        float time = metronome.ToSeconds(hit.Offset);
                        float timeEndPoint = metronome.ToSeconds(hit.Offset + hit.HoldLength);
                        if (timeEndPoint < PeekRange.x - dOffset || time > PeekRange.y + dOffset) 
                            continue;

                        float hitPosition = hit.Position;
                        float hitLength = hit.Length;
                        if (DraggingItem != null && DraggingItem.Contains(hit))
                        {
                            bool isShift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                            if (isShift) hitLength += DragPositionDelta;
                            else hitPosition += DragPositionDelta;
                        }

                        float start = InverseLerpUnclamped(vpStart, vpEnd, hitPosition);
                        float end = InverseLerpUnclamped(vpStart, vpEnd, hitPosition + hitLength);
                        float position = Mathf.Floor(-start * height) - 3;
                        float length = Mathf.Floor((end - start) * height) + 2;

                        // Kept in the frame at zero length while it is being dragged, so the dragger's game object
                        // is not deactivated out from under the press that is holding it
                        bool isResizedHit = DraggingDuration != null && DraggingDuration.Contains(hit);

                        if (!Mathf.Approximately(time, timeEndPoint) || isResizedHit)
                        {
                            var tail = GetItemTail(tailCount);
                            RectTransform tailRectTransform = tail.rectTransform;
                            tailRectTransform.anchorMin = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, time), 1);
                            tailRectTransform.anchorMax = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, timeEndPoint), 1);
                            tailRectTransform.anchoredPosition = new Vector2(0, position);
                            tailRectTransform.sizeDelta = new Vector2(0, length);

                            if (ItemTailHandles[tailCount])
                                ItemTailHandles[tailCount].Item = hit;

                            tailCount++;
                        }
                        if (time < PeekRange.x - dOffset || time > PeekRange.y + dOffset) 
                            continue;

                        var item = GetTimelineItem(count);
                        item.Icon.sprite = hit.Type == HitObject.HitType.Normal 
                            ? NormalHitIcon : CatchHitIcon;
                    
                        RectTransform rt = (RectTransform)item.transform;
                        rt.anchorMin = rt.anchorMax = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, time), 1);
                        rt.anchoredPosition = new Vector2(0, position);
                        rt.sizeDelta = new Vector2(6, length);

                        item.SetItem(hit);

                        count++;
                    }

                    break;
                }
                case TimelineMode.HitObjects:
                    Blocker.SetActive(true);
                    BlockerLabel.text = "No lane selected - Select a lane first to view its Hit Objects.";
                    break;
            }

            StoryboardText.alpha = InspectorPanel.main.CurrentObject == null || InspectorPanel.main.CurrentHierarchyObject is not Storyboardable ? 0.5f : 1f;

            for (int i = count; i < Items.Count; i++)
                if (Items[i].gameObject.activeSelf)
                    Items[i].gameObject.SetActive(false);

            for (int i = tailCount; i < ItemTails.Count; i++)
                if (ItemTails[i].gameObject.activeSelf)
                    ItemTails[i].gameObject.SetActive(false);

            for (int i = labelCount; i < Labels.Count; i++)
                if (Labels[i].gameObject.activeSelf)
                    Labels[i].gameObject.SetActive(false);

            for (int i = graphCount; i < Graphs.Count; i++)
                if (Graphs[i].gameObject.activeSelf)
                    Graphs[i].gameObject.SetActive(false);

            for (int i = sbcount; i < StoryboardEntries.Count; i++)
                if (StoryboardEntries[i].gameObject.activeSelf)
                    StoryboardEntries[i].gameObject.SetActive(false);
        
            if (ItemHeight != times.Count)
            {
                ItemHeight = times.Count;
                UpdateScrollbar();
            }

            if (InspectorPanel.main.CurrentHierarchyObject is Lane activeLane &&
                (CurrentMode is TimelineMode.LaneSteps or TimelineMode.HitObjects))
            {
                LaneStartRect.anchorMax = new (
                    Mathf.InverseLerp(PeekRange.x, PeekRange.y, metronome.ToSeconds(activeLane.LaneSteps[0].Offset)), 
                    LaneStartRect.anchorMax.y
                );
                LaneEndRect.anchorMin = new (
                    Mathf.InverseLerp(PeekRange.x, PeekRange.y, metronome.ToSeconds(activeLane.LaneSteps[^1].Offset)), 
                    LaneEndRect.anchorMin.y
                );
            }
            else 
            {
                LaneStartRect.anchorMax = SongStartRect.anchorMax;
                LaneEndRect.anchorMin = SongEndRect.anchorMin;
            }
        }

        private float[] GetEaseGraphValues(IEaseDirective easing)
        {
            float[] values = new float[64];
            float interval = 1f / (values.Length - 1);

            for (int i = 0; i < values.Length; i++) 
                values[i] = easing.Get(i * interval);

            return values;
        }

        private List<Lane> GetLanesInTimeline()
        {
            switch (LaneFilterMode)
            {
                case LaneFilterMode.All:
                    return Chartmaker.main.CurrentChart.Lanes;
                case LaneFilterMode.HierarchyVisible:
                {
                    List<Lane> lanes = new();
                    foreach(HierarchyItemHolder item in HierarchyPanel.main.Holders)
                        if (item.Target.Target is Lane lane) 
                            lanes.Add(lane);
                
                    lanes.Sort((x, y) => x.LaneSteps[0].Offset.CompareTo(y.LaneSteps[0].Offset));
                    return lanes;
                }
                default:
                    return null;
            }
        }

        #endregion

        #region Beat Lines

        // tickTime describes the left edge of the buffer in seconds.
        // tickViewportWidth is the visible pixel width; texWidth = 9 * tickViewportWidth.
        // Reconstruction triggers when the viewport has consumed more than 62% of
        // the available margin on either side (i.e. drifted > 2.17× viewport widths
        // from the buffer centre).
        const int   TICK_BUFFER_MULT           = 3;   // total buffer = this × viewport
        const int   TICK_BUFFER_PADDING        = 1;   // padding on each side in viewport widths
        const float TICK_RECONSTRUCT_THRESHOLD = 0.62f;
        const int   TICK_GRADIENT_HEIGHT       = 8;    // [Optimization] 8px + Clamp + Bilinear = sharp bottom + smooth non-linear fade
        const int   TICK_MAX_LABEL_COUNT       = 50;

        int    tickViewportWidth = 0;
        float  tickTime, tickLastDensity = 0;

        void UpdateTickTexture(Metronome metronome)
        {
            if (TicksImage == null || Mathf.Approximately(PeekRange.x, PeekRange.y) || metronome.Stops.Count == 0)
            {
                if (TicksImage != null) TicksImage.enabled = false;
                HideAllTicks();
                return;
            }
                
            if (TicksHolder.rect.width <= 0) return;

            if (!TicksImage.enabled)
                TicksImage.enabled = true;

            int vpWidth  = Mathf.Max(1, (int)TicksHolder.rect.width);
            int texWidth = Mathf.Min(vpWidth * TICK_BUFFER_MULT, Mathf.Min(SystemInfo.maxTextureSize, 16384));

            float density = (PeekRange.y - PeekRange.x) * metronome.GetStop(PeekRange.x, out _).BPM / vpWidth / 8;
            float factor  = Mathf.Log(density, SeparationFactor);

            // step = seconds per viewport pixel
            float step = (PeekRange.y - PeekRange.x) / vpWidth;

            // Left edge of the viewport in buffer-column space
            float viewportLeftSec = PeekRange.x;

            Texture2D texture = TicksImage.texture as Texture2D;

            // Viewport pixel width changed → full rebuild
            if (tickViewportWidth != vpWidth)
            {
                texture = null;
                tickViewportWidth = vpWidth;
            }

            // Density changed significantly (delta > 1e-4) -> full rebuild
            if (density == 0 || !(Math.Abs(tickLastDensity / density - 1) < 0.0001f))
                texture = null; // Push to null handler for rebuild

            if (!texture || texture.width != texWidth)
            {
                // Rebuilder
                Texture2D stagingTex = new Texture2D(texWidth, TICK_GRADIENT_HEIGHT, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode   = TextureWrapMode.Clamp,
                };
                tickLastDensity = density;
                // Centre the buffer on the current viewport
                tickTime   = viewportLeftSec - step * vpWidth * TICK_BUFFER_PADDING;
                TriggerTickBake(stagingTex, texWidth, vpWidth, step, metronome, factor);
            }
            else
            {
                // How many buffer columns does the viewport left edge currently occupy?
                int viewportLeftCol = Mathf.RoundToInt((viewportLeftSec - tickTime) / step);

                // Reconstruct if viewport has drifted past the threshold on either side.
                float reconstructMargin = TICK_BUFFER_PADDING * vpWidth * TICK_RECONSTRUCT_THRESHOLD;
                if (viewportLeftCol < reconstructMargin || viewportLeftCol + vpWidth > texWidth - reconstructMargin)
                {
                    // Recentre buffer on current viewport
                    tickTime   = viewportLeftSec - step * vpWidth * TICK_BUFFER_PADDING;
                    TriggerTickBake(texture, texWidth, vpWidth, step, metronome, factor);
                }
                else 
                {
                    // Viewport is well inside the buffer — just update the UV rect, no texture writes needed.
                    float uvLeft = (float)viewportLeftCol / texWidth;
                    float uvSize = (float)vpWidth / texWidth;
                    TicksImage.uvRect = new Rect(uvLeft, 0f, uvSize, 1f);
                }
            }

            UpdateTickLabels(metronome, factor, Themer.main.Keys["TimelineTickMain"]);
        }

        void TriggerTickBake(Texture2D texture, int texWidth, int vpWidth, float step, Metronome metronome, float factor)
        {
            if (_tickBakeInFlight) return;

            int needed = texWidth * TICK_GRADIENT_HEIGHT;
            if (_tickBakeResultBuffer == null || _tickBakeResultBuffer.Length != needed)
                _tickBakeResultBuffer = new Color[needed];

            // Capture theme colors safely on main thread
            var theme = Themer.main.Keys;
            Dictionary<int, Color> tickColors = new();
            tickColors[1] = theme.TryGetValue("TimelineTickMain",  out var vMain)  ? vMain  : Color.white; // 1/1
            tickColors[2] = theme.TryGetValue("TimelineTick2",     out var v2)     ? v2     : tickColors[1];  // 1/2
            tickColors[3] = theme.TryGetValue("TimelineTick3",     out var v3)     ? v3     : tickColors[1];  // 1/3
            tickColors[4] = theme.TryGetValue("TimelineTick4",     out var v4)     ? v4     : tickColors[2];  // 1/4
            tickColors[6] = theme.TryGetValue("TimelineTick6",     out var v6)     ? v6     : tickColors[3];  // 1/6
            tickColors[8] = theme.TryGetValue("TimelineTick8",     out var v8)     ? v8     : tickColors[4];  // 1/8
            tickColors[0] = theme.TryGetValue("TimelineTickOther", out var vOther) ? vOther : tickColors[8];  // Unknown

            // Capture data for background thread
            Color[] buffer = _tickBakeResultBuffer;
            float bakeTickTime = tickTime;
            float bakeFactor = factor;
            int sepFactor = SeparationFactor;
            
            // Metronome data
            List<BPMStop> stopsCopy = new List<BPMStop>(metronome.Stops.Count);
            foreach(var s in metronome.Stops) stopsCopy.Add(s.DeepClone());

            _tickBakeInFlight = true;
            _tickBakeReady = false;
            _tickBakeDstTexture = texture;

            // Calculate UV rect for current view
            int viewportLeftCol = Mathf.RoundToInt((PeekRange.x - bakeTickTime) / step);
            float uvLeft = (float)viewportLeftCol / texWidth;
            float uvSize = (float)vpWidth / texWidth;
            _tickBakeUVRect = new Rect(uvLeft, 0f, uvSize, 1f);

            // Push to background thread
            Task.Run(() =>
            {
                BakeTicksTask(buffer, texWidth, step, bakeTickTime, bakeFactor, sepFactor, stopsCopy, tickColors);
                _tickBakeReady = true;
                _tickBakeInFlight = false;
            });
        }

        void BakeTicksTask(Color[] pixels, int texWidth, float step, float bakeTickTime, float factor, int sepFactor, List<BPMStop> stops, Dictionary<int, Color> tickColors)
        {
            int texHeight = TICK_GRADIENT_HEIGHT;
            System.Array.Clear(pixels, 0, pixels.Length);

            float bufferStartSec = bakeTickTime;
            float bufferEndSec   = bakeTickTime + texWidth * step;

            // Local metronome-like logic for background thread
            float ToBeat(float seconds)
            {
                if (stops.Count == 0) return float.NaN;
                float totalBeats = 0;
                for (var stopIndex = 0; stopIndex < stops.Count; stopIndex++)
                {
                    float currentBeatPosition = (seconds - stops[stopIndex].Offset) / (60 / stops[stopIndex].BPM);
                    if (stopIndex + 1 < stops.Count)
                    {
                        float sectionBeats = (stops[stopIndex + 1].Offset - stops[stopIndex].Offset) / (60 / stops[stopIndex].BPM);
                        if (currentBeatPosition <= sectionBeats) return totalBeats + currentBeatPosition;
                        totalBeats += sectionBeats;
                    }
                    else return totalBeats + currentBeatPosition;
                }
                return totalBeats;
            }

            // Local functions to reduce ecternal call overhead
            
            float ToSeconds(float beat)
            {
                if (stops.Count == 0) return float.NaN;
                for (var stopIndex = 0; stopIndex < stops.Count; stopIndex++)
                {
                    float timeInSeconds = beat * (60 / stops[stopIndex].BPM) + stops[stopIndex].Offset;
                    if (stopIndex + 1 < stops.Count)
                    {
                        float sectionBeats = (stops[stopIndex + 1].Offset - stops[stopIndex].Offset) / (60 / stops[stopIndex].BPM);
                        if (beat <= sectionBeats) return timeInSeconds;
                        beat -= sectionBeats;
                    }
                    else return timeInSeconds;
                }
                return 0;
            }

            BeatPosition LocalBeatFloor(float time, int f, int sep)
            {
                int fMin = (int)Math.Pow(sep, Math.Max(f, 0));
                int fMax = (int)Math.Pow(sep, Math.Max(-f, 0));
                return new((int)(Mathf.Floor(time / fMin) * fMin), fMax == 1 ? 0 : (int)(Mathf.Floor(time % 1 * fMax)), fMax);
            }

            BeatPosition LocalBeatInterval(int f, int sep)
            {
                int fMin = (int)Math.Pow(sep, Math.Max(f, 0));
                int fMax = (int)Math.Pow(sep, Math.Max(-f, 0));
                return f >= 0 ? new(fMin) : new(0, 1, fMax);
            }

            int LocalGetSeparationFactor(BeatPosition time, int sep)
            {
                if (time.Denominator == 1)
                {
                    if (time.Number == 0) return 1000; // int.MaxValue
                    int s = 0;
                    while (time.Number % Math.Pow(sep, s + 1) == 0) s++;
                    return s;
                }
                return -Mathf.RoundToInt(Mathf.Log(time.Denominator, sep));
            }

            Color LocalGetBeatColor(BeatPosition time)
            {
                if (tickColors.TryGetValue(time.Denominator, out Color c)) return c;
                return tickColors[0];
            }

            BeatPosition beat     = LocalBeatFloor(ToBeat(bufferStartSec), Mathf.FloorToInt(factor), sepFactor);
            BeatPosition interval = LocalBeatInterval(Mathf.FloorToInt(factor), sepFactor);
            float        end      = ToBeat(bufferEndSec);
            int          drawn    = 0;

            while (beat < end && drawn <= 9000)
            {
                float beatSec = ToSeconds((float)beat);
                int   col     = Mathf.RoundToInt((beatSec - bakeTickTime) / step);

                if (col >= 0 && col < texWidth)
                {
                    float beatDensity = LocalGetSeparationFactor(beat, sepFactor) - factor;
                    float alpha       = Mathf.Clamp01((Mathf.Pow(1.5f, beatDensity) - 1) / (Mathf.Pow(1.5f, 3) - 1)) * .5f;
                    Color baseColor   = LocalGetBeatColor(beat) * new Color(1, 1, 1, alpha);

                    for (int y = 0; y < texHeight; y++)
                    {
                        float t = (float)y / (texHeight - 1);
                        pixels[y * texWidth + col] = Color.Lerp(baseColor, Color.clear, t * t);
                    }
                }

                beat += interval;
                drawn++;
            }
        }

        readonly Dictionary<BeatPosition, string> _BeatStringCache = new();

        string GetBeatString(BeatPosition beat)
        {
            if (!_BeatStringCache.TryGetValue(beat, out string s))
                _BeatStringCache[beat] = s = beat.ToString();
            return s;
        }

        void UpdateTickLabels(Metronome metronome, float factor, Color labelColor)
        {
            int labelCount = 0;

            BeatPosition beat     = BeatFloor(metronome.ToBeat(PeekRange.x), Mathf.FloorToInt(factor), SeparationFactor);
            BeatPosition interval = BeatInterval(Mathf.FloorToInt(factor), SeparationFactor);
            float        end      = metronome.ToBeat(PeekRange.y);

            while (beat < end && labelCount < TICK_MAX_LABEL_COUNT)
            {
                float beatDensity = GetSeparationFactor(beat, SeparationFactor) - factor;
                float labelAlpha  = Mathf.Clamp01(beatDensity - 2.5f) * .5f;

                if (labelAlpha > 0)
                {
                    TimelineTick tick;
                    if (Ticks.Count <= labelCount)
                    {
                        tick = Instantiate(TickSample, TicksHolder);
                        Ticks.Add(tick);
                    }
                    else
                    {
                        tick = Ticks[labelCount];
                        if (!tick.gameObject.activeSelf)
                            tick.gameObject.SetActive(true);
                    }

                    RectTransform rt = (RectTransform)tick.transform;
                    float normX = (metronome.ToSeconds(beat) - PeekRange.x) / (PeekRange.y - PeekRange.x);
                    rt.anchorMin = new(normX, 0f);
                    rt.anchorMax = new(normX, 1f);

                    tick.Image.color = Color.clear;
                    tick.Label.color = labelColor;
                    tick.Label.alpha = labelAlpha;
                    tick.Label.text  = GetBeatString(beat);

                    labelCount++;
                }

                beat += interval;
            }

            for (int i = labelCount; i < Ticks.Count; i++)
                if (Ticks[i].gameObject.activeSelf)
                    Ticks[i].gameObject.SetActive(false);

            // Prune pool back to a reasonable size to avoid accumulation from rapid scroll
            int poolCap = TICK_MAX_LABEL_COUNT + 8;
            while (Ticks.Count > poolCap)
            {
                Destroy(Ticks[^1].gameObject);
                Ticks.RemoveAt(Ticks.Count - 1);
            }
        }

        void HideAllTicks()
        {
            foreach (var t in Ticks)
                if (t.gameObject.activeSelf)
                    t.gameObject.SetActive(false);
        }

        public void DiscardTickTexture()
        {
            if (TicksImage == null) return;
            _tickBakeInFlight = false;
            _tickBakeReady = false;
            _tickBakeDstTexture = null;
            _tickBakeResultBuffer = null;
            Destroy(TicksImage.texture);
            TicksImage.texture = null;
            tickLastDensity    = 0;
            tickViewportWidth  = 0;
        }

        #endregion

        #region Beat Lines Utils

        string FormatNumber(float number, int type) 
        {
            return type switch
            {
                0 => number.ToString("0.###"),
                1 => number.ToString("0.##"),
                2 => number.ToString("0.#"),
                3 => number.ToString("0"),
                4 => number.ToString("0.###e0"),
                5 => number.ToString("0.##e0"),
                6 => number.ToString("0.#e0"),
                7 => number.ToString("0e0"),
                _ => "…",
            };
        }

        private void NumberLabelTest(float number, TMP_Text label, float targetSize) 
        {
            int type = 0;
            label.text = FormatNumber(number, type);
            label.ForceMeshUpdate();
        
            while (true) 
            {
                if (label.textBounds.size.x <= targetSize) 
                    break;
            
                if (type >= 7)
                {
                    label.text = "…";
                    label.ForceMeshUpdate();
                
                    if (label.textBounds.size.x > targetSize)
                        label.text = "";
                    break;
                }
                type++;
                label.text = FormatNumber(number, type);
                label.ForceMeshUpdate();
            }
        }

        private void NumberLabelTest(float number1, TMP_Text label1, float number2, TMP_Text label2, float targetSize) 
        {
            int type1 = 0, type2 = 0;
        
            label1.text = FormatNumber(number1, type1);
            label1.ForceMeshUpdate();
        
            label2.text = FormatNumber(number2, type2);
            label2.ForceMeshUpdate();
       
            while (true) 
            {
                float width1 = label1.textBounds.size.x;
                float width2 = label2.textBounds.size.x;
           
                if (width1 + width2 <= targetSize)
                    break;
            
                if (type1 >= 7 && type2 >= 7)
                {
                    label1.text = label2.text = "…";
                    label1.ForceMeshUpdate(); label2.ForceMeshUpdate();
                    if (label1.textBounds.size.x + label2.textBounds.size.x > targetSize) 
                        label1.text = label2.text = "";
                    break;
                }
            
                if ((width1 > width2 && type1 < 7) || type2 >= 7) 
                {
                    type1++;
                    label1.text = FormatNumber(number1, type1);
                    label1.ForceMeshUpdate();
                }
                else
                {
                    type2++;
                    label2.text = FormatNumber(number2, type2);
                    label2.ForceMeshUpdate();
                }
            }
        }

        #endregion

        #region Waveform

        // Flat sbyte[] audio cache populated once on clip load.
        // Interleaved: index = sample * channels + channel, range [-127, 127].
        sbyte[] _WaveCache;
        int     _WaveCacheChannels;
        int     _WaveCacheFrequency;

        struct WaveformStats { public float Min, Max, RmsSqSum; }

        // Mip chain constants.
        // WaveMipBaseSize: samples per bin at level 0.
        // WaveMipLevels:   total levels; level N covers WaveMipBaseSize << N samples per bin.
        // WaveSbyteMax:    sbyte range max; divide to normalise to [-1, 1].
        const int   WAVE_MIP_BASE_SIZE = 4;
        const int   WAVE_MIP_LEVELS    = 16;
        const float WAVE_DOMAIN_MAX    = 127f;

        WaveformStats[][] _WaveMipChain; // tiered stats built from _WaveCache; levels appended as they complete

        public void CacheWaveformData()
        {
            AudioClip clip = Chartmaker.main.SongSource.clip;
            if (clip == null) { _WaveCache = null; _WaveMipChain = null; return; }

            int channels     = clip.channels;
            int samples      = clip.samples;
            int totalSamples = samples * channels;
            int chunkSamples = clip.frequency * channels; // one second of audio per chunk

            _WaveCache          = new sbyte[totalSamples];
            _WaveCacheChannels  = channels;
            _WaveCacheFrequency = clip.frequency;

            float[] chunk = new float[chunkSamples];
            int written = 0;
            while (written < samples)
            {
                int count = Mathf.Min(chunkSamples / channels, samples - written);
                clip.GetData(chunk, written);
                int end = written * channels + count * channels;
                for (int i = written * channels; i < end; i++)
                    _WaveCache[i] = (sbyte)Mathf.RoundToInt(Mathf.Clamp(chunk[i - written * channels], -1f, 1f) * WAVE_DOMAIN_MAX);
                written += count;
            }

            // Build the mip chain on a background thread. Level 0 is assigned to
            // _WaveMipChain immediately so baking can start; higher levels are appended
            // as they complete and become visible to the main thread via the array reference.
            Task.Run(() =>
            {
                sbyte[] localCache = _WaveCache;
                if (localCache == null) return;

                var mipChain = new WaveformStats[WAVE_MIP_LEVELS][];

                // Level 0: built directly from raw cache
                int count0  = samples / WAVE_MIP_BASE_SIZE;
                mipChain[0] = new WaveformStats[count0 * channels];

                for (int i = 0; i < count0; i++)
                {
                    for (int ch = 0; ch < channels; ch++)
                    {
                        float min = 1f, max = -1f, rmsSqSum = 0f;
                        int start = i * WAVE_MIP_BASE_SIZE * channels + ch;
                        for (int s = 0; s < WAVE_MIP_BASE_SIZE; s++)
                        {
                            float val = localCache[start + s * channels] / WAVE_DOMAIN_MAX;
                            if (val < min) min = val;
                            if (val > max) max = val;
                            rmsSqSum += val * val;
                        }
                        mipChain[0][i * channels + ch] = new WaveformStats { Min = min, Max = max, RmsSqSum = rmsSqSum };
                    }
                }

                _WaveMipChain = mipChain; // level 0 now visible; baking may start

                // Levels 1..N: each downsampled from the previous level
                for (int m = 1; m < WAVE_MIP_LEVELS; m++)
                {
                    if (_WaveMipChain == null) return; // chart was unloaded

                    int count = samples / (WAVE_MIP_BASE_SIZE << m);
                    var level = new WaveformStats[count * channels];

                    for (int i = 0; i < count; i++)
                    {
                        for (int ch = 0; ch < channels; ch++)
                        {
                            var s1 = mipChain[m - 1][(i * 2)     * channels + ch];
                            var s2 = mipChain[m - 1][(i * 2 + 1) * channels + ch];
                            level[i * channels + ch] = new WaveformStats
                            {
                                Min      = Math.Min(s1.Min, s2.Min),
                                Max      = Math.Max(s1.Max, s2.Max),
                                RmsSqSum = s1.RmsSqSum + s2.RmsSqSum
                            };
                        }
                    }

                    mipChain[m] = level; // appended; visible to main thread via _WaveMipChain
                }
            });

            DiscardWaveform();
            UpdateTimeline(true);
        }

        // Read-ahead waveform buffer: dynamically sized to cover WaveTargetBufferSeconds.
        const int   WAVE_BUFFER_PADDING        = 4;
        const float WAVE_RECONSTRUCT_THRESHOLD = 0.62f;
        const float WAVE_TARGET_BUFFER_SECONDS = 60f;     // aim for this many seconds of buffer total
        const float WAVE_DENSITY_EPSILON       = 0.0001f; // relative density delta that triggers a rebake

        int   _WaveViewportWidth  = 0;
        int   _WaveViewportHeight = 0;
        float _WaveTime, _WaveStep, _WaveViewStep, _WaveLastDensity = 0;

        // Spectrogram: circular-buffer column-by-column state
        int      _WaveOffset;
        bool[]   _WaveBaked;
        bool     _WaveTimeouted;
        Color[]  _SpectroLineBuffer;

        volatile bool _BakeInFlight  = false;
        volatile bool _BakeReady     = false;
        Texture2D     _BakeDstTexture;
        Color[]       _BakeResultBuffer;

        int ComputeWaveTexWidth(int vpWidth, float step)
        {
            int targetCols = Mathf.RoundToInt(WAVE_TARGET_BUFFER_SECONDS / step);
            int minCols    = vpWidth * (WAVE_BUFFER_PADDING * 2 + 1);
            int preferred  = Mathf.Max(targetCols, minCols);
            return Mathf.Clamp(preferred, vpWidth, Mathf.Min(SystemInfo.maxTextureSize, 16384));
        }

        public void UpdateWaveform()
        {
            if (
                    TimelineHeight <= 0
                    || Mathf.Approximately(PeekRange.y, PeekRange.x)
                    || Options.WaveformMode == 0
                    || _WaveCache == null
                )
            {
                WaveformImage.enabled = false;
                return;
            }

            if (!isDragged && Options.WaveformIdle < (Chartmaker.main.IsPlaying ? 1 : 0))
            {
                // Scrolling range needs a re-bake every frame to stay aligned; hide instead.
                if (_RangeMoved)
                {
                    if (WaveformImage.enabled) WaveformImage.enabled = false;

                    return;
                }

                // Static range costs nothing to leave on screen.
                if (!WaveformImage.enabled) return;
            }

            if (!WaveformImage.enabled)
                WaveformImage.enabled = true;

            Color color = Themer.main.Keys["TimelineTickMain"];

            RectTransform waveRT = WaveformImage.rectTransform;
            int vpWidth  = Mathf.Max(1, (int)waveRT.rect.width);
            int vpHeight = Mathf.Max(1, (int)waveRT.rect.height);

            if (waveRT.rect.width <= 0 || waveRT.rect.height <= 0) return;

            // ── Spectrogram: original circular-buffer column-by-column bake ──
            if (Options.WaveformMode == 2)
            {
                UpdateWaveformSpectrogram(vpWidth, vpHeight, color);
                return;
            }

            float step     = (PeekRange.y - PeekRange.x) / vpWidth;
            float density  = _WaveCacheFrequency * step;
            int   texWidth = ComputeWaveTexWidth(vpWidth, step);

            // Waveform mode packs one row per audio channel.
            int texHeight = Mathf.Max(1, _WaveCacheChannels);

            Texture2D texture = WaveformImage.texture as Texture2D;

            if (_WaveViewportWidth != vpWidth || _WaveViewportHeight != vpHeight)
            {
                texture = null;
                _WaveViewportWidth  = vpWidth;
                _WaveViewportHeight = vpHeight;
            }

            // Invalidate texture if density changed enough to warrant a rebake.
            if (!(Math.Abs(_WaveLastDensity / density - 1) < WAVE_DENSITY_EPSILON))
                texture = null;

            // Always track current viewport step for LOD — independent of bake cadence
            _WaveViewStep = step;

            if (!texture || texture.height != texHeight)
            {
                // Bake into a staging texture — keep old texture on WaveformImage until
                // _bakeReady fires, so zoom shows a lo-res stretched hold instead of blank.
                Texture2D stagingTex = new Texture2D(texWidth, texHeight, TextureFormat.RGBAHalf, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode   = TextureWrapMode.Clamp,
                };
                _WaveLastDensity = density;
                _WaveStep        = step;
                _WaveTime        = PeekRange.x - step * vpWidth * WAVE_BUFFER_PADDING;
                TriggerWaveBake(stagingTex, texWidth, texHeight, step);
            }
            else
            {
                // Rebuild if the viewport has scrolled too close to either edge of the buffer.
                int   viewportLeftCol   = Mathf.RoundToInt((PeekRange.x - _WaveTime) / _WaveStep);
                float reconstructMargin = WAVE_BUFFER_PADDING * vpWidth * WAVE_RECONSTRUCT_THRESHOLD;

                if (viewportLeftCol < reconstructMargin || viewportLeftCol + vpWidth > texWidth - reconstructMargin)
                {
                    // Recentre
                    _WaveTime = PeekRange.x - step * vpWidth * WAVE_BUFFER_PADDING;
                    _WaveStep = step;
                    TriggerWaveBake(texture, texWidth, texHeight, step);
                }
            }

            // Duration-based UV mapping: scales perfectly even during rapid zooming
            float texDuration = _WaveStep * texWidth;
            float uvLeft = (PeekRange.x - _WaveTime) / texDuration;
            float uvSize = (PeekRange.y - PeekRange.x) / texDuration;
            WaveformImage.uvRect = new Rect(uvLeft, 0f, uvSize, 1f);

            // Update waveform properties based on timeline zoom
            if (WaveformImage.material != null)
            {
                WaveformImage.material.SetFloat(WaveformChannels, _WaveCacheChannels);
                WaveformImage.material.SetFloat(WaveformThickness, 1f / _WaveViewportHeight);
                WaveformImage.material.SetFloat(WaveformDarkAlpha, Mathf.Clamp(Mathf.Sqrt(5 / density), 0.5f, 0.8f));
            }
        }

        // Spectrogram: circular-buffer column-by-column bake on the main thread.
        // Uses _WaveCache for sample reads; capped per-frame by a 15ms stopwatch timeout.
        void UpdateWaveformSpectrogram(int vpWidth, int vpHeight, Color color)
        {
            Texture2D texture = null;
            if (WaveformImage.texture is Texture2D imageTexture)
                texture = imageTexture;

            if (!texture || texture.width != vpWidth || texture.height != vpHeight)
            {
                Destroy(WaveformImage.texture);
                WaveformImage.texture = texture = new Texture2D(vpWidth, vpHeight);
                _WaveBaked  = new bool[vpWidth];
                _WaveOffset = 0;
            }

            float step    = (PeekRange.y - PeekRange.x) / vpWidth;
            float density = _WaveCacheFrequency * step;
            float sec     = Mathf.Floor(PeekRange.x / step - 1) * step;
            int   waveNewOffset = (int)((sec - _WaveTime) / step);

            if (!(Math.Abs(_WaveLastDensity / density - 1) < WAVE_DENSITY_EPSILON) || Mathf.Abs(_WaveOffset - waveNewOffset) >= texture.width)
            {
                Destroy(WaveformImage.texture);
                WaveformImage.texture = texture = new Texture2D(vpWidth, vpHeight);
                _WaveBaked       = new bool[vpWidth];
                _WaveLastDensity = density;
                _WaveTime        = sec;
                _WaveOffset      = 0;
                waveNewOffset    = 0;
            }

            // Pad line buffer if needed
            if (_SpectroLineBuffer == null || _SpectroLineBuffer.Length < texture.height)
                _SpectroLineBuffer = new Color[texture.height];
            else
                Array.Clear(_SpectroLineBuffer, 0, _SpectroLineBuffer.Length);

            // Clear scrolled-out columns
            while (_WaveOffset < waveNewOffset)
            {
                int sLine = (_WaveOffset % texture.width + texture.width) % texture.width;
                _WaveBaked[sLine] = false;
                texture.SetPixels(sLine, 0, 1, texture.height, _SpectroLineBuffer);
                _WaveOffset++;
            }
            while (_WaveOffset > waveNewOffset)
            {
                int sLine = (_WaveOffset % texture.width + texture.width) % texture.width;
                _WaveBaked[sLine] = false;
                texture.SetPixels(sLine, 0, 1, texture.height, _SpectroLineBuffer);
                _WaveOffset--;
            }

            WaveformImage.uvRect = new Rect(_WaveOffset / (float)texture.width, 0, 1, 1);

            WaveformImage.material = null;

            int   channels   = _WaveCacheChannels;
            int   resolution = 512;
            float denY       = 1f / texture.height * channels;

            float[][] fft = new float[channels][];
            for (int i = 0; i < channels; i++)
                fft[i] = new float[resolution];

            FrequencyScale freqScale = Chartmaker.Preferences.FrequencyScale;
            float          freqMin   = Chartmaker.Preferences.FrequencyMin;
            float          freqMax   = Chartmaker.Preferences.FrequencyMax;
            FFTWindow      fftWindow = Chartmaker.Preferences.FFTWindow;

            FrequencyScaling.GetScalingFunctions(freqScale, out var scale, out var unscale);
            float minScale = scale(freqMin);
            float maxScale = scale(freqMax);

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            bool Timeout() => stopwatch.ElapsedMilliseconds >= 15;
            _WaveTimeouted = false;

            for (int x = 0; x < texture.width; x++)
            {
                int sampleLine = ((x + _WaveOffset) % texture.width + texture.width) % texture.width;
                if (_WaveBaked[sampleLine]) continue;

                float colSec = _WaveTime + (x + _WaveOffset) * step;
                int   pos    = ((int)(colSec * _WaveCacheFrequency) - resolution / 2) * channels;

                if (pos >= 0 && pos + resolution * channels <= _WaveCache.Length)
                {
                    for (int y = 0; y < resolution * channels; y++)
                    {
                        int ch = (pos + y) % channels;
                        int p  = y / channels;
                        fft[ch][p] = _WaveCache[pos + y] / WAVE_DOMAIN_MAX;
                    }
                    foreach (var t in fft)
                        FFT.Transform(t, fftWindow);
                }

                float sPos = 0;
                for (int y = 0; y < texture.height; y++)
                {
                    int   ch    = Mathf.FloorToInt(sPos);
                    float cPos  = Mathf.Clamp(unscale(Mathf.Lerp(minScale, maxScale, sPos % 1)) / _WaveCacheFrequency * resolution, 0, resolution - 1);
                    float value = Mathf.Sqrt(Mathf.Lerp(fft[ch][Mathf.FloorToInt(cPos)], fft[ch][Mathf.CeilToInt(cPos)], cPos % 1) / resolution * cPos) / 4;
                    _SpectroLineBuffer[y] = color * new Color(1, 1, 1, value);
                    sPos += denY;
                }
                texture.SetPixels(sampleLine, 0, 1, texture.height, _SpectroLineBuffer);
                _WaveBaked[sampleLine] = true;

                if (Timeout())
                {
                    _WaveTimeouted = true;
                    break;
                }
            }

            texture.Apply();
        }

        Color[] _WavePixelBuffer;

        void TriggerWaveBake(Texture2D texture, int texWidth, int texHeight, float step)
        {
            if (_BakeInFlight) return;

            int needed = texWidth * texHeight;
            if (_WavePixelBuffer == null || _WavePixelBuffer.Length != needed)
                _WavePixelBuffer = new Color[needed];

            // Capture locals for the background thread
            Color[] buffer   = _WavePixelBuffer;
            float   viewStep = _WaveViewStep;
            float   bakeTime = _WaveTime;

            _BakeInFlight     = true;
            _BakeReady        = false;
            _BakeDstTexture   = texture;
            _BakeResultBuffer = buffer;

            WaveformImage.material = WaveformMaterial;

            Task.Run(() =>
            {
                WaveBakeWaveform(buffer, texWidth, step, viewStep, bakeTime);
                _BakeReady    = true;
                _BakeInFlight = false;
            });
        }

        WaveformStats[] _WaveStatsBuffer;

        void WaveBakeWaveform(Color[] pixels, int texWidth, float step, float viewStep, float bakeTime)
        {
            sbyte[] localWaveCache = _WaveCache;
            if (localWaveCache == null) return;

            int channels = _WaveCacheChannels;
            int freq     = _WaveCacheFrequency;

            // LOD selection driven by viewport step (what the user sees), not bake step.
            int sampleWindowPerChannel = Mathf.Max(1, Mathf.CeilToInt(freq * viewStep));

            // Raw sample window used as fallback when no mip level is coarse enough.
            float density    = freq * step;
            int sampleWindow = Mathf.Max(1, Mathf.CeilToInt(density / channels) * channels);

            // Pick the finest mip level whose bin size meets or exceeds sampleWindowPerChannel.
            // Falls back to raw samples (-1) when zoomed in past the base bin size.
            int mipIndex = -1;
            if (_WaveMipChain != null)
            {
                for (int m = 0; m < _WaveMipChain.Length; m++)
                {
                    if (_WaveMipChain[m] == null) break;
                    if ((WAVE_MIP_BASE_SIZE << m) >= sampleWindowPerChannel) break;
                    mipIndex = m;
                }
            }

            // Pass 1: compute stats (min/max/rms) per column per channel.
            int statsCount = channels * texWidth;
            if (_WaveStatsBuffer == null || _WaveStatsBuffer.Length != statsCount)
                _WaveStatsBuffer = new WaveformStats[statsCount];

            for (int ch = 0; ch < channels; ch++)
            {
                for (int x = 0; x < texWidth; x++)
                {
                    float min      = 1f, max = -1f, rms = 0f;
                    float secStart = bakeTime + x * step;
                    float secEnd   = secStart + step;

                    if (mipIndex >= 0)
                    {
                        WaveformStats[] targetMip = _WaveMipChain[mipIndex];

                        int window = WAVE_MIP_BASE_SIZE << mipIndex;
                        int posStart = Mathf.FloorToInt(secStart * freq / window) * channels + ch;
                        int posEnd = Mathf.FloorToInt(secEnd * freq / window) * channels + ch;
                        posEnd = Mathf.Min(Math.Max(posEnd, posStart + 1), targetMip.Length);

                        float rmsSqSumAccum = 0f;
                        int actualSamples = 0;

                        if (posStart >= 0 && posStart < targetMip.Length)
                        {
                            for (int i = posStart; i < posEnd; i += channels)
                            {
                                var stats = targetMip[i];
                                if (stats.Min < min) min = stats.Min;
                                if (stats.Max > max) max = stats.Max;
                                rmsSqSumAccum += stats.RmsSqSum;
                                actualSamples += window;
                            }
                            if (actualSamples > 0)
                                rms = Mathf.Sqrt(rmsSqSumAccum / actualSamples);
                        }
                    }
                    else
                    {
                        int posStart = Mathf.FloorToInt(secStart * freq) * channels + ch;
                        int posEnd = Mathf.FloorToInt(secEnd * freq) * channels + ch;
                        posEnd = Mathf.Min(Math.Max(posEnd, posStart + 1), localWaveCache.Length);

                        if (posStart >= 0 && posStart < localWaveCache.Length)
                        {
                            int samplesRead = 0;
                            for (int i = posStart; i < posEnd; i += channels)
                            {
                                float sample = localWaveCache[i] / 127f;
                                if (sample < min) min = sample;
                                if (sample > max) max = sample;
                                rms += sample * sample;
                                samplesRead++;
                            }
                            if (samplesRead > 0)
                                rms = Mathf.Sqrt(rms / samplesRead);
                        }
                    }

                    _WaveStatsBuffer[ch * texWidth + x] = new WaveformStats { Min = min, Max = max, RmsSqSum = rms };
                }
            }

            // Pass 2: write pixels, bridging each column to its neighbours so bars connect.
            // min is pulled down to the previous column's max, max is pulled up to the next
            // column's min — guaranteeing no gaps without blurring the packed values.
            for (int ch = 0; ch < channels; ch++)
            {
                for (int x = 0; x < texWidth; x++)
                {
                    var cur  = _WaveStatsBuffer[ch * texWidth + x];
                    float min = cur.Min;
                    float max = cur.Max;

                    if (x > 0)
                    {
                        float prevMax = _WaveStatsBuffer[ch * texWidth + x - 1].Max;
                        if (prevMax < min) min = prevMax;
                        float prevMin = _WaveStatsBuffer[ch * texWidth + x - 1].Min;
                        if (prevMin > max) max = prevMin;
                    }

                    // Pack into pixel: R=(min+1)/2, G=(max+1)/2, B=RMS
                    // Each channel gets its own row in the texture
                    pixels[ch * texWidth + x] = new Color((min + 1) * 0.5f, (max + 1) * 0.5f, cur.RmsSqSum, 1f);
                }
            }
        }

        public void DiscardWaveform()
        {
            _BakeInFlight     = false;
            _BakeReady        = false;
            _BakeDstTexture   = null;
            _BakeResultBuffer = null;
            Destroy(WaveformImage.texture);
            WaveformImage.texture = null;
            _WaveLastDensity    = 0;
            _WaveViewportWidth  = 0;
            _WaveViewportHeight = 0;
            _WaveBaked          = null;
            _WaveOffset         = 0;
            _WaveTimeouted      = true;
        }

        #endregion

        #region Density Graph

        Material _DensityGraphMat = null;

        bool _DensityGraphDirty       = false;
        float _DensityGraphDirtyTimer = 0;

        public void UpdateDensityGraph()
        {
            Color color = Themer.main.Keys["TimelineTickMain"];

                // Initialize the density map
                Texture2D texture = null;
                if (DensityGraphImage.texture is Texture2D imageTexture)
                    texture = imageTexture;

                RectTransform graphRT = DensityGraphImage.rectTransform;
                if (!texture || texture.width != (int)graphRT.rect.width || texture.height != (int)graphRT.rect.height)
                {
                    Destroy(DensityGraphImage.texture);
                    DensityGraphImage.texture = texture = new Texture2D((int)graphRT.rect.width, (int)graphRT.rect.height, TextureFormat.ARGB32, false);
                }

                // Calculate the density map
                const float RANGE_PADDING_PX = 20;

                float[] densityMap = new float[texture.width / 3];
                float densityMapPaddingSec = (Chartmaker.main.SongSource.clip.length + 10)
                    / texture.width * RANGE_PADDING_PX;
                Vector2 densityMapRange = new (
                    -densityMapPaddingSec - 5,
                    Chartmaker.main.SongSource.clip.length + 5 + densityMapPaddingSec
                );

                void AddAtTime(float weight, float time)
                {

                    int pos = Mathf.FloorToInt(
                        Mathf.InverseLerp(densityMapRange.x, densityMapRange.y, time)
                            * texture.width / 3
                    );

                    if (pos < 0 || pos >= densityMap.Length) return;

                    densityMap[pos] += weight;
                }

                if (Chartmaker.main.CurrentChart != null)
                {
                    foreach (Lane lane in Chartmaker.main.CurrentChart.Lanes)
                    {
                        foreach (HitObject hit in lane.Objects)
                        {
                            float time = Chartmaker.main.CurrentSong.Timing.ToSeconds(hit.Offset);
                            float weight = hit.Type == HitObject.HitType.Normal ? 3 : 1;
                            if (hit.Flickable)
                            {
                                weight++;
                                if (float.IsFinite(hit.FlickDirection)) weight++;
                            }
                            AddAtTime(weight, time);

                            for (float t = 0; t < hit.HoldLength; t += 0.5f)
                            {
                                float tickTime = Chartmaker.main.CurrentSong.Timing.ToSeconds(hit.Offset + t);
                                AddAtTime(1, tickTime);
                            }
                        } 
                    }
                }

                float densityMapMax = Mathf.Max(densityMap) + 1;

                // Draw the density map
                if (!_DensityGraphMat)
                {
                    
                    Shader shader = Shader.Find("Hidden/Internal-Colored");
                    _DensityGraphMat = new Material(shader);
                    _DensityGraphMat.SetInt(DensityGraphCull, (int)UnityEngine.Rendering.CullMode.Off);
                    _DensityGraphMat.SetInt(DensityGraphZWrite, 0);
                    _DensityGraphMat.SetInt(DensityGraphZTest, (int)UnityEngine.Rendering.CompareFunction.Always);
                }

                RenderTexture currentTexture = RenderTexture.active;
                RenderTexture drawingTexture = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
                RenderTexture.active = drawingTexture;

                _DensityGraphMat.SetPass(0);
                GL.Clear(true, true, Color.clear);
                GL.PushMatrix();
                GL.LoadOrtho();
                GL.Begin(GL.QUADS);
                GL.Color(color);
                for (int i = 0; i < densityMap.Length; i++)
                {
                    float density = densityMap[i];
                    float heightY = density / densityMapMax * 0.9f + (density > 0 ? 1 : 0) * 0.05f;
                    Vector2[] corners = new Vector2[] {
                        new ((i * 3 + 1f) / texture.width, 0),
                        new ((i * 3 + 3f) / texture.width, 0),
                        new ((i * 3 + 3f) / texture.width, heightY),
                        new ((i * 3 + 1f) / texture.width, heightY),
                    };
                    GL.Vertex(corners[0]);
                    GL.Vertex(corners[1]);
                    GL.Vertex(corners[2]);
                    GL.Vertex(corners[3]);
                }
                GL.End();
                GL.PopMatrix();

                Graphics.CopyTexture(drawingTexture, texture);
                RenderTexture.active = currentTexture;
                RenderTexture.ReleaseTemporary(drawingTexture);

                _DensityGraphDirty = false;
                _DensityGraphDirtyTimer = 0;
        }

        public void SetDensityGraphDirty(float timeout = 1)
        {
            _DensityGraphDirty = true;
            _DensityGraphDirtyTimer = timeout;
        }

        #endregion

        #region Scrollbar

        private void UpdateScrollbar()
        {
            if (ItemHeight > TimelineHeight)
            {
                if (ScrollOffset > ItemHeight - TimelineHeight)
                {
                    ScrollOffset = ItemHeight - TimelineHeight;
                    UpdateItems();
                }
                VerticalScrollbar.gameObject.SetActive(true);
                VerticalScrollbar.value = ScrollOffset / (float)(ItemHeight - TimelineHeight);
                VerticalScrollbar.size = TimelineHeight / (float)ItemHeight;
            }
            else
            {
                ScrollOffset = 0;
                VerticalScrollbar.gameObject.SetActive(false);
            }
        }

        public void SetScrollbar(float value)
        {
            int offset = Mathf.RoundToInt(value * (ItemHeight - TimelineHeight));
            if (ScrollOffset != offset)
            {
                ScrollOffset = offset;
                UpdateItems();
            }
            UpdateScrollbar();
        }

        private float RoundBeat(float time) 
        {
            Metronome metronome = Chartmaker.main.CurrentSong.Timing;
        
            float density = (PeekRange.y - PeekRange.x) * metronome.GetStop(time, out _).BPM / TicksHolder.rect.width / 8;
            float factor = Mathf.Floor(Mathf.Log(density, SeparationFactor));
            float step = Mathf.Pow(SeparationFactor, factor + 1);
        
            return Mathf.Round(metronome.ToBeat(time) / step) * step;
        }

        public BeatPosition ToRoundedBeat(float beat) 
        {
            Metronome metronome = Chartmaker.main.CurrentSong.Timing;
       
            float density = (PeekRange.y - PeekRange.x) * metronome.GetStop(beat, out _).BPM / TicksHolder.rect.width / 8;
            float factor = Mathf.Floor(Mathf.Log(density, SeparationFactor));
            float step = Mathf.Pow(SeparationFactor, -1 - factor);
        
            if (step > 1) 
            {
                return new BeatPosition(
                    Mathf.FloorToInt(Mathf.Abs(beat)) * Math.Sign(beat),
                    Mathf.RoundToInt(Mathf.Abs(beat % 1) * step) * Math.Sign(beat),
                    (int)step);
            } 
            else 
            {
                return new BeatPosition((int)(Mathf.Floor(beat * step) / step));
            }
        }

        /// <summary>
        /// Stops a beat-position drag once its earliest hit object would cross into the
        /// pre-song break. The whole selection shares one delta, so the delta is trimmed
        /// rather than the individual offsets, keeping the drag undoable as one move.
        /// </summary>
        BeatPosition ClampHitObjectDrag(IList targets, BeatPosition delta)
        {
            Chartmaker chartmaker = Chartmaker.main;

            if (chartmaker.CurrentSong == null)
                return delta;

            BeatPosition earliest = default;
            bool found = false;

            foreach (object item in targets)
                if (item is HitObject hit && (!found || hit.Offset < earliest))
                {
                    earliest = hit.Offset;
                    found = true;
                }

            if (!found)
                return delta;

            BeatPosition floor = chartmaker.EarliestHitOffset;

            return earliest + delta < floor ? floor - earliest : delta;
        }

        #endregion

        #region Beat Utils

        BeatPosition BeatFloor(float time, int factor, int sep) 
        {
            int fMin = (int)Math.Pow(sep, Math.Max(factor, 0));
            int fMax = (int)Math.Pow(sep, Math.Max(-factor, 0));
    
            return new(
                (int)(Mathf.Floor(time / fMin) * fMin),
                fMax == 1 ? 0 : (int)(Mathf.Floor(time % 1 * fMax)),
                fMax
            );
        }
        BeatPosition BeatInterval(int factor, int sep) 
        {
            int fMin = (int)Math.Pow(sep, Math.Max(factor, 0));
            int fMax = (int)Math.Pow(sep, Math.Max(-factor, 0));
     
            return new(0, fMin, fMax);
        }

        static int GetSeparationFactor(BeatPosition time, int sep) 
        {
            if (time.Denominator == 1) 
            {
                if (time.Number == 0) return int.MaxValue;
                int s = 0;
                while (time.Number % Mathf.Pow(sep, s + 1) == 0) s++;
                return s;
            }
            else 
            {
                return -Mathf.RoundToInt(Mathf.Log(time.Denominator, sep));
            }
        }

        Color GetBeatColor(BeatPosition time)
        {
            switch (time.Denominator)
            {
                case 1:      return Themer.main.Keys["TimelineTickMain"];
                case 2:      return Themer.main.Keys["TimelineTick2"];
                case 4:      return Themer.main.Keys["TimelineTick4"];
                case 8:      return Themer.main.Keys["TimelineTick8"];
                case 3:      return Themer.main.Keys["TimelineTick3"];
                case 6:      return Themer.main.Keys["TimelineTick6"];
                default:     return Themer.main.Keys["TimelineTickOther"];
            }
        }

        #endregion

        #region Timeline Interactivity

        float InverseLerpUnclamped(float start, float end, float value)
        {
            return (value - start) / (end - start);
        }

        Vector2 lastLimit;

        // Set when PeekRange moved, distinguishing a scroll from a play/pause rebuild.
        // UpdateWaveform runs after lastLimit is reassigned, so it can't tell on its own.
        bool _RangeMoved;
    
        TimelineDragMode dragMode;
        Vector2          dragStart, dragEnd;
        float            timeStart, timeEnd, beatStart, beatEnd;
        public bool isDragged { get; private set; }

        PointerEventData      lastDrag;
        private Vector2       initialPreviewersPosition;
        private RectTransform hitobjectRect;

        public bool IsTimelineDragging()
        {
            return (int)dragMode % 2 == 1;
        }
        
        /// <summary>
        /// Maps a point in <see cref="ItemsHolder"/> local space onto the storyboard attribute row it sits on.
        /// The clamp is applied after <see cref="ScrollOffset"/>, so a point past the bottom edge resolves to the
        /// last attribute rather than the last visible row.
        /// </summary>
        int GetTimestampRow(TimestampType[] types, float localY) =>
            Math.Clamp(Mathf.FloorToInt((ItemsHolder.rect.height - localY - 3) / 24) + ScrollOffset, 0, types.Length - 1);

        /// <summary>
        /// The world Y a hit object's preview has to sit at for the drop to land under it. The creation path
        /// quantises the pointer to 1/20ths of the visible range and then centres the note on the result, and
        /// UpdateItems places the item's top from that - so a preview tracking the raw pointer is off by up to
        /// half a step plus half a length, and the note appears to jump on release. Mirrors all three steps.
        /// </summary>
        float GetHitPreviewWorldY(float localY)
        {
            float vpStart = .5f - VerticalScale * .5f + VerticalOffset;
            float vpEnd = .5f + VerticalScale * .5f + VerticalOffset;
            float height = ItemsHolder.rect.height - 8;

            float snapped = Mathf.Lerp(vpStart, vpEnd, Mathf.Round(Mathf.Clamp01(1 - (localY - 4) / height) / .05f) * .05f);
            float position = snapped - Options.NewHitObjectLength / 2;
            float anchored = Mathf.Floor(-InverseLerpUnclamped(vpStart, vpEnd, position) * height) - 3;

            return ItemsHolder.TransformPoint(new Vector3(0, ItemsHolder.rect.yMax + anchored, 0)).y;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            bool contains(RectTransform rt)                  => RectTransformUtility.RectangleContainsScreenPoint(rt, eventData.pressPosition, eventData.pressEventCamera);
            bool localPos(RectTransform rt, out Vector2 pos) => RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.pressPosition, eventData.pressEventCamera, out pos);
         
            isDragged = false;
            lastDrag = eventData;
            DraggingItem = null;
            DraggingDuration = null;
            
            if (contains(ItemsHolder))
            {
                if (eventData.button == PointerEventData.InputButton.Middle)
                    dragMode = TimelineDragMode.TimelineDrag;
                else if (eventData.button == PointerEventData.InputButton.Right || PickerPanel.main.CurrentTimelinePickerMode == TimelinePickerMode.Select)
                    dragMode = TimelineDragMode.Select;
                else
                    dragMode = TimelineDragMode.Timeline;

                localPos(ItemsHolder, out dragStart);

                dragEnd = dragStart;
                timeStart = timeEnd = Mathf.Lerp(PeekRange.x, PeekRange.y, dragStart.x / ItemsHolder.rect.width);

                Metronome metronome = Chartmaker.main.CurrentSong.Timing;
                beatStart = RoundBeat(timeStart);

                if (eventData.button != PointerEventData.InputButton.Left) 
                    return;

                TimelinePickerMode mode = PickerPanel.main.CurrentTimelinePickerMode;

                if (mode is TimelinePickerMode.Lane or TimelinePickerMode.LaneStep or TimelinePickerMode.BPMStop)
                {
                    Previewer.gameObject.SetActive(true);
                    Previewer.gameObject.transform.position = eventData.pressPosition;
                    initialPreviewersPosition = Previewer.gameObject.transform.position;
                }
                else if (mode is TimelinePickerMode.CatchHit or TimelinePickerMode.NormalHit or TimelinePickerMode.Timestamp)
                {
                    PreviewerTail.gameObject.SetActive(true);
    
                    if (mode is TimelinePickerMode.CatchHit or TimelinePickerMode.NormalHit)
                    {
                        hitobjectRect = PreviewerTail.GetComponent<RectTransform>();
                        PreviewerTail.Icon.sprite = mode == TimelinePickerMode.NormalHit
                            ? NormalHitIcon : CatchHitIcon;
        
                        float vpStart = .5f - VerticalScale * .5f + VerticalOffset;
                        float vpEnd = .5f + VerticalScale * .5f + VerticalOffset;
                        float height = ItemsHolder.rect.height - 8;
        
                        float start = InverseLerpUnclamped(vpStart, vpEnd, eventData.position.y);
                        float end = InverseLerpUnclamped(vpStart, vpEnd, eventData.position.y + Options.NewHitObjectLength);
                        float length = Mathf.Floor((end - start) * height) + 2;
        
                        hitobjectRect.sizeDelta = new Vector2(6, length);
                    }

                    PreviewerTail.gameObject.transform.position = eventData.pressPosition;

                    if (mode is TimelinePickerMode.CatchHit or TimelinePickerMode.NormalHit)
                        PreviewerTail.gameObject.transform.position *= new Vector3Frag(y: GetHitPreviewWorldY(dragStart.y));

                    initialPreviewersPosition = PreviewerTail.gameObject.transform.position;
                }
                
                AudioSource source = Chartmaker.main.SongSource;
                float time = Mathf.Clamp(metronome.ToSeconds(beatStart), Chartmaker.PreSongLimit, source.clip.length);

                Chartmaker.main.SeekTo(time);

            }
            else if (eventData.button == PointerEventData.InputButton.Right) 
            {
                dragMode = TimelineDragMode.SeekBarRightClick;
                // Immediately call OnDrag to set current time
                OnDrag(eventData);
            }
            else if (contains(PeekStartSlider))
            {
                dragMode = TimelineDragMode.PeekStart;
                localPos(PeekStartSlider, out dragStart);
            }
            else if (contains(PeekEndSlider))
            {
                dragMode = TimelineDragMode.PeekEnd;
                localPos(PeekEndSlider, out dragStart);
            }
            else if (contains(CurrentTimeSlider))
            {
                dragMode = TimelineDragMode.CurrentTime;
                localPos(CurrentTimeSlider, out dragStart);
            }
            else if (contains(PeekRangeSlider))
            {
                dragMode = TimelineDragMode.PeekRange;
                localPos(PeekRangeSlider, out dragStart);
            }
            else 
                dragMode = TimelineDragMode.None;
        }

        public void BeginDragItem(IList items, PointerEventData eventData) 
        {
            DraggingItem = items;
            DraggingDuration = null;
            dragMode = TimelineDragMode.ItemDrag;

            DragRowDelta = 0;
            DragPositionDelta = 0;
            DragVerticalBlocked = false;
            PlayerView.main.ClearHitPositionPreview();
        
            bool localPos(RectTransform rt, out Vector2 pos) => RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.pressPosition, eventData.pressEventCamera, out pos);
            localPos(ItemsHolder, out dragStart);

            dragEnd = dragStart;
            timeStart = timeEnd = Mathf.Lerp(PeekRange.x, PeekRange.y, dragStart.x / ItemsHolder.rect.width);
        
            Metronome metronome = Chartmaker.main.CurrentSong.Timing;
            beatStart = RoundBeat(timeStart);
        
            ChartmakerHistory history = Chartmaker.main.History;
            IChartmakerAction last = history.ActionsBehind.Count == 0 ? null : history.ActionsBehind.Peek();

            // Seeded from whichever action OnDrag will go on to reuse, which depends on what is being dragged:
            // lanes and BPM stops each have their own, everything else shares the beat position one. Matching only
            // some of them leaves the offset at zero while OnDrag still reuses and undoes the action carrying it,
            // so the selection jumps back by the previous drag's whole distance the moment the pointer moves.
            DraggingItemOffset =
                last is ChartmakerTimelineDragFloatAction floatMove && Equals(floatMove.Targets, DraggingItem)
                    ? floatMove.Value
                : last is ChartmakerTimelineDragLaneAction laneMove && Equals(laneMove.Targets, DraggingItem)
                    ? laneMove.Value
                : last is ChartmakerTimelineDragBeatPositionAction beatMove && Equals(beatMove.Targets, DraggingItem)
                    ? beatMove.Value
                : 0;
        }

        /// <summary>
        /// Starts a length drag from a tail's dragger. The pointer's travel becomes a single beat delta shared by
        /// the whole selection, so items of differing lengths keep their spacing instead of collapsing onto one
        /// length the way a per-item assignment would.
        /// </summary>
        public void BeginDragDuration(IList items, object anchor, PointerEventData eventData)
        {
            // Snapshotted, not aliased: the caller hands over the live selection list, and an action holding that
            // would retarget itself whenever the selection changes, so undo would hit a different set than redo did
            List<object> targets = new();
            foreach (object item in items)
                targets.Add(item);

            DraggingDuration = targets;
            DraggingItem = null;
            DragDurationAction = null;
            dragMode = TimelineDragMode.DurationDrag;
            lastDrag = eventData;

            bool localPos(RectTransform rt, out Vector2 pos) => RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.pressPosition, eventData.pressEventCamera, out pos);
            localPos(ItemsHolder, out dragStart);

            dragEnd = dragStart;
            timeStart = timeEnd = Mathf.Lerp(PeekRange.x, PeekRange.y, dragStart.x / ItemsHolder.rect.width);
            beatStart = RoundBeat(timeStart);

            float anchorEnd = GetItemEnd(anchor);
            DragDurationAnchor = float.IsNaN(anchorEnd) ? beatStart : anchorEnd;

            MeasureDurationDragLimits();
        }

        /// <summary>
        /// The length a tail draws, whichever field the item keeps it in.
        /// </summary>
        static float GetItemDuration(object item) => item switch {
            HitObject hit => hit.HoldLength,
            Timestamp ts  => ts.Duration,
            _             => float.NaN,
        };

        /// <summary>
        /// The beat an item's tail ends on, whichever fields it keeps its start and length in.
        /// </summary>
        static float GetItemEnd(object item) => item switch {
            HitObject hit => hit.Offset + hit.HoldLength,
            Timestamp ts  => ts.Offset + ts.Duration,
            _             => float.NaN,
        };

        /// <summary>
        /// Whether a timestamp spanning <paramref name="from"/> to <paramref name="to"/> on <paramref name="row"/>
        /// would overlap one already there - the rule the creation path applies when it decides whether to accept
        /// the timestamp a drag just drew. Touching end to start is not an overlap; anything past that is.
        /// </summary>
        bool IsTimestampRangeBlocked(Storyboardable thing, int row, float from, float to)
        {
            TimestampType[] types = thing.timestampTypes;
            if (row < 0 || row >= types.Length)
                return false;

            TimestampIDs id = types[row].ID;
            float start = Mathf.Min(from, to);
            float duration = Mathf.Abs(to - from);

            return thing.Storyboard.Timestamps.FindIndex(x => x.ID == id && (
                (x.Offset < start + duration && start < x.Offset + x.Duration)
                || (x.Duration == 0 && duration == 0 && Mathf.Approximately(x.Offset, start))
            )) >= 0;
        }

        /// <summary>
        /// Works out how far the selection may shrink and grow, measured once against the lengths the drag started
        /// from. The whole selection stops together at whichever member runs out of room first, so a drag never
        /// collapses differing lengths onto one value or pushes a timestamp into its neighbour on the same row.
        /// </summary>
        void MeasureDurationDragLimits()
        {
            DragDurationFloor = 0;
            DragDurationCeiling = float.PositiveInfinity;

            if (DraggingDuration == null || DraggingDuration.Count <= 0)
                return;

            float shortest = float.MaxValue;
            foreach (object item in DraggingDuration)
            {
                float length = GetItemDuration(item);
                if (!float.IsNaN(length))
                    shortest = Mathf.Min(shortest, length);
            }
            DragDurationFloor = shortest == float.MaxValue ? 0 : Mathf.Max(shortest, 0);

            // Only the storyboard limits growth: a timestamp may not overlap another on its row, the same rule the
            // creation path and the vertical drag enforce. The drag stops at the boundary rather than crossing it.
            if (CurrentMode != TimelineMode.Storyboard || InspectorPanel.main.CurrentObject is not Storyboardable thing)
                return;

            Storyboard storyboard = thing.Storyboard;
            foreach (object item in DraggingDuration)
            {
                if (item is not Timestamp ts) continue;

                float end = ts.Offset + ts.Duration;
                foreach (Timestamp other in storyboard.Timestamps)
                {
                    // A neighbour in the drag constrains just the same: every length grows by one shared delta, so
                    // ends move and offsets do not, and this one's end can still reach that one's start
                    if (ReferenceEquals(other, ts) || other.ID != ts.ID || other.Offset < end)
                        continue;

                    DragDurationCeiling = Mathf.Min(DragDurationCeiling, other.Offset - end);
                }
            }

            DragDurationCeiling = Mathf.Max(DragDurationCeiling, 0);
        }

        /// <summary>
        /// Rewrites this gesture's history entry to match the pointer. The entry is undone before every rewrite, so
        /// the limits measured at the start stay valid against the lengths the drag began from.
        /// </summary>
        void UpdateDurationDrag()
        {
            if (DraggingDuration == null || DraggingDuration.Count <= 0)
                return;

            ChartmakerHistory history = Chartmaker.main.History;

            if (DragDurationAction == null)
            {
                // The same modify action the inspector writes when a length is typed into it, one per target and
                // wrapped as a single entry - each carries the length the drag started from, so the entry says
                // what it did rather than by how much
                DragDurationAction = new ChartmakerCompositeAction {
                    Name = "Resize " + Chartmaker.GetItemName(DraggingDuration),
                };

                foreach (object item in DraggingDuration)
                {
                    string keyword = item switch {
                        HitObject => "HoldLength",
                        Timestamp => "Duration",
                        _         => null,
                    };
                    if (keyword == null) continue;

                    float length = GetItemDuration(item);
                    DragDurationAction.Actions.Add(new ChartmakerModifyAction {
                        Item = item,
                        Keyword = keyword,
                        From = length,
                        To = length,
                    });
                }

                history.ActionsBehind.Push(DragDurationAction);
            }
            else DragDurationAction.Undo();

            // Snapped by destination rather than by movement: the grabbed tail's end lands on the gridline under
            // the pointer. Snapping the movement instead makes the delta a whole number of grid steps, so zoomed
            // out a short drag rounds to nothing while a longer one arrives all at once.
            DragDurationValue = Mathf.Clamp(beatEnd - DragDurationAnchor, -DragDurationFloor, DragDurationCeiling);

            foreach (IChartmakerAction action in DragDurationAction.Actions)
                if (action is ChartmakerModifyAction modify)
                    modify.To = (float)modify.From + DragDurationValue;

            DragDurationAction.Redo();

            Chartmaker.main.OnHistoryDo();
            Chartmaker.main.OnHistoryUpdate();
        }

        /// <summary>
        /// Ends a length drag. A gesture that moved nothing takes its entry back off the stack rather than leaving
        /// an undo step that does nothing. Safe to call when no drag is running.
        /// </summary>
        public void EndDragDuration()
        {
            if (dragMode != TimelineDragMode.DurationDrag && DraggingDuration == null)
                return;

            ChartmakerHistory history = Chartmaker.main.History;

            if (DragDurationAction != null
                && history.ActionsBehind.Count > 0 && ReferenceEquals(history.ActionsBehind.Peek(), DragDurationAction))
            {
                // A gesture that ends where it started takes its entry back rather than leaving an undo step that
                // does nothing - and leaves the redo stack alone, since it undid its own work on the way out
                if (Mathf.Approximately(DragDurationValue, 0))
                {
                    DragDurationAction.Undo();
                    history.ActionsBehind.Pop();
                }
                else history.ActionsAhead.Clear();

                Chartmaker.main.OnHistoryUpdate();
            }

            DraggingDuration = null;
            DragDurationAction = null;
            DragDurationValue = 0;
            DragDurationFloor = 0;
            DragDurationCeiling = float.PositiveInfinity;

            // The handle owns this gesture end to end, so the panel's own press and end-drag handlers - which are
            // what normally clear this - never run for it
            isDragged = false;

            if (dragMode == TimelineDragMode.DurationDrag)
                dragMode = TimelineDragMode.None;
        }

        /// <summary>
        /// Recomputes the previewed vertical offset for the selection being dragged. Nothing is written to the
        /// chart here - the preview only feeds the render pass until <see cref="CommitVerticalDrag"/> runs.
        /// </summary>
        void UpdateVerticalDragPreview()
        {
            if (DraggingItem == null || DraggingItem.Count <= 0)
                return;

            switch (CurrentMode)
            {
                case TimelineMode.Storyboard when InspectorPanel.main.CurrentObject is Storyboardable thing:
                {
                    TimestampType[] types = thing.timestampTypes;
                    int delta = GetTimestampRow(types, dragEnd.y) - GetTimestampRow(types, dragStart.y);

                    // Clamp against the selection's extremes, so every dragged timestamp stays in range and
                    // the selection keeps its relative row spacing instead of piling up at an edge.
                    int lowest = int.MaxValue, highest = int.MinValue;
                    foreach (object item in DraggingItem)
                    {
                        if (item is not Timestamp ts) continue;
                        int row = Array.FindIndex(types, x => x.ID == ts.ID);
                        lowest = Math.Min(lowest, row);
                        highest = Math.Max(highest, row);
                    }
                    if (lowest > highest)
                        return;

                    DragRowDelta = Math.Clamp(delta, -lowest, types.Length - 1 - highest);

                    // A drop is refused when a moved timestamp would land on top of one already on that row,
                    // matching the rule the creation path enforces.
                    DragVerticalBlocked = false;
                    if (DragRowDelta == 0)
                        return;

                    Storyboard storyboard = thing.Storyboard;
                    foreach (object item in DraggingItem)
                    {
                        if (item is not Timestamp ts) continue;
                        int row = Array.FindIndex(types, x => x.ID == ts.ID);
                        TimestampIDs newID = types[Math.Clamp(row + DragRowDelta, 0, types.Length - 1)].ID;

                        if (storyboard.Timestamps.FindIndex(x =>
                                !DraggingItem.Contains(x) && x.ID == newID && (
                                    (x.Offset < ts.Offset + ts.Duration && ts.Offset < x.Offset + x.Duration)
                                    || (x.Duration == 0 && ts.Duration == 0 && Mathf.Approximately(x.Offset, ts.Offset))
                                )) >= 0)
                        {
                            DragVerticalBlocked = true;
                            break;
                        }
                    }
                    break;
                }
                case TimelineMode.HitObjects:
                {
                    float vpStart = .5f - VerticalScale * .5f + VerticalOffset;
                    float vpEnd = .5f + VerticalScale * .5f + VerticalOffset;
                    float height = ItemsHolder.rect.height - 8;

                    float from = Mathf.Clamp01(1 - (dragStart.y - 4) / height);
                    float to = Mathf.Clamp01(1 - (dragEnd.y - 4) / height);

                    // Quantized in viewport space like the creation path, so the step stays a constant
                    // fraction of the panel instead of growing as the vertical zoom tightens
                    DragPositionDelta = Mathf.Round((to - from) / .05f) * .05f * VerticalScale;

                    // The timeline draws the offset itself (see UpdateItems); the player view cannot, because it
                    // renders from the chart, so it is handed the same offset to overlay while the drag is live.
                    PlayerView.main.SetHitPositionPreview(DraggingItem, DragPositionDelta);
                    break;
                }
            }
        }

        /// <summary>
        /// Applies the previewed vertical offset to the chart as a single undo entry. A blocked storyboard drag
        /// commits nothing, leaving the tails on the rows they started from.
        /// </summary>
        void CommitVerticalDrag(IList dragged, int rowDelta, float positionDelta, bool blocked)
        {
            if (dragged == null || dragged.Count <= 0)
                return;

            ChartmakerCompositeAction composite = new();

            if (CurrentMode == TimelineMode.Storyboard && InspectorPanel.main.CurrentObject is Storyboardable thing)
            {
                if (blocked || rowDelta == 0)
                    return;

                TimestampType[] types = thing.timestampTypes;
                composite.Name = "Retarget " + Chartmaker.GetItemName(dragged);

                foreach (object item in dragged)
                {
                    if (item is not Timestamp ts) continue;
                    int row = Array.FindIndex(types, x => x.ID == ts.ID);

                    composite.Actions.Add(new ChartmakerModifyAction {
                        Item = ts,
                        Keyword = "ID",
                        From = ts.ID,
                        To = types[Math.Clamp(row + rowDelta, 0, types.Length - 1)].ID,
                    });
                }
            }
            else if (CurrentMode == TimelineMode.HitObjects)
            {
                if (Mathf.Approximately(positionDelta, 0))
                    return;

                bool isShift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                composite.Name = (isShift ? "Resize " : "Move ") + Chartmaker.GetItemName(dragged);

                foreach (object item in dragged)
                {
                    if (item is not HitObject hit) continue;
                    if (isShift)
                    {
                        composite.Actions.Add(new ChartmakerMoveHitObjectEndAction {
                            Item = hit,
                            Offset = new Vector3(positionDelta, 0, 0),
                        });
                    }
                    else
                    {
                        composite.Actions.Add(new ChartmakerMoveHitObjectAction {
                            Item = hit,
                            Offset = new Vector3(positionDelta, 0, 0),
                        });
                    }
                }
            }
            else return;

            if (composite.Actions.Count <= 0)
                return;

            ChartmakerHistory history = Chartmaker.main.History;
            history.ActionsBehind.Push(composite);
            composite.Redo();
            history.ActionsAhead.Clear();
            Chartmaker.main.OnHistoryDo();
            Chartmaker.main.OnHistoryUpdate();
        }

        private Image pseudoTail = null;

        volatile bool _tickBakeInFlight = false;
        volatile bool _tickBakeReady    = false;
        Texture2D     _tickBakeDstTexture;
        Color[]       _tickBakeResultBuffer;
        Rect          _tickBakeUVRect;
        public void OnDrag(PointerEventData eventData)
        {
            isDragged = true;
                if (dragMode == TimelineDragMode.None) 
                    return;

                Chartmaker chartmaker = Chartmaker.main;
                Vector2 limit = new(
                    Mathf.Min(PeekRange.x, PeekLimit.x),
                    Mathf.Max(PeekRange.y, PeekLimit.y)
                );
            
                float width = limit.y - limit.x;
                float time;
            
                bool localPos(RectTransform rt, out Vector2 pos) => RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out pos);
            
                // Timeline dragging

                if (IsTimelineDragging())
                {

                    localPos(ItemsHolder, out dragEnd);

                    // Auto-scroll when pointer overshoots the left or right edge.
                    // Speed scales linearly with overshoot distance, capped at 3× viewport width per second.
                    float holderWidth  = ItemsHolder.rect.width;
                    float overshoot    = dragEnd.x < 0 ? dragEnd.x : dragEnd.x > holderWidth ? dragEnd.x - holderWidth : 0f;
                    if (overshoot != 0f)
                    {
                        float viewportSec  = PeekRange.y - PeekRange.x;
                        float scrollSpeed  = Mathf.Clamp(overshoot / holderWidth, -3f, 3f) * viewportSec;
                        float scrollDelta  = scrollSpeed * Time.unscaledDeltaTime;
                        PeekRange.x = Mathf.Clamp(PeekRange.x + scrollDelta, limit.x, limit.y - viewportSec);
                        PeekRange.y = PeekRange.x + viewportSec;
                    }

                    timeEnd = Mathf.Lerp(PeekRange.x, PeekRange.y, dragEnd.x / holderWidth);

                    Metronome metronome = Chartmaker.main.CurrentSong.Timing;
                    beatEnd = RoundBeat(timeEnd);

                    if (dragMode == TimelineDragMode.DurationDrag)
                    {
                        UpdateDurationDrag();
                    }
                    else if (DraggingItem != null)
                    {
                        if (DraggingItem.Count <= 0) return;

                        ChartmakerHistory history = Chartmaker.main.History;
                        switch (DraggingItem[0])
                        {
                            case Lane:
                            {
                                ChartmakerTimelineDragLaneAction action;
                                IChartmakerAction last = history.ActionsBehind.Count == 0 ? null : history.ActionsBehind.Peek();
                                
                                if (last is ChartmakerTimelineDragLaneAction lastMove && Equals(lastMove.Targets, DraggingItem))
                                {
                                    action = lastMove;
                                    action.Undo();
                                } 
                                else 
                                {
                                    action = new ChartmakerTimelineDragLaneAction
                                    {
                                        Targets = DraggingItem,
                                    };
                                    
                                    history.ActionsBehind.Push(action);
                                }
                                action.Value = ToRoundedBeat(beatEnd - beatStart + DraggingItemOffset);
                                action.Redo();

                                break;
                            }
                            case BPMStop:
                            {
                                ChartmakerTimelineDragFloatAction action;
                                IChartmakerAction last = history.ActionsBehind.Count == 0 ? null : history.ActionsBehind.Peek();
                                if (last is ChartmakerTimelineDragFloatAction lastMove && Equals(lastMove.Targets, DraggingItem))
                                {
                                    action = lastMove;
                                    action.Undo();
                                } 
                                else 
                                {
                                    action = new ChartmakerTimelineDragFloatAction {
                                        Targets = DraggingItem,
                                    };
                                    history.ActionsBehind.Push(action);
                                }
                                action.Value = timeEnd - timeStart + DraggingItemOffset;
                                action.Redo();

                                break;
                            }
                            default:
                            {
                                ChartmakerTimelineDragBeatPositionAction action;
                                var last = history.ActionsBehind.Count == 0 ? null : history.ActionsBehind.Peek();
                                if (last is ChartmakerTimelineDragBeatPositionAction lastMove && Equals(lastMove.Targets, DraggingItem))
                                {
                                    action = lastMove;
                                    action.Undo();
                                } 
                                else 
                                {
                                    action = new ChartmakerTimelineDragBeatPositionAction {
                                        Targets = DraggingItem,
                                    };
                                    history.ActionsBehind.Push(action);
                                }
                                action.Value = ClampHitObjectDrag(DraggingItem, ToRoundedBeat(beatEnd - beatStart + DraggingItemOffset));
                                action.Redo();

                                break;
                            }
                        }
                        UpdateVerticalDragPreview();

                        history.ActionsAhead.Clear();
                        Chartmaker.main.OnHistoryDo();
                        Chartmaker.main.OnHistoryUpdate();
                    } 
                    else switch (dragMode)
                    {
                        case TimelineDragMode.TimelineDrag:
                        {
                            float offset = Mathf.Clamp(-eventData.delta.x * (PeekRange.y - PeekRange.x) / TicksHolder.rect.width, limit.x - PeekRange.x, limit.y - PeekRange.y);
                            PeekRange.x += offset;
                            PeekRange.y += offset;

                            break;
                        }
                        case TimelineDragMode.Select:
                        {
                            SelectionRect.gameObject.SetActive(true);
                    
                            if (CurrentMode is TimelineMode.Storyboard or TimelineMode.HitObjects)
                            {
                                SelectionRect.anchorMin = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, Mathf.Min(timeStart, timeEnd)), 0);
                                SelectionRect.anchorMax = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, Mathf.Max(timeStart, timeEnd)), 0);
                                SelectionRect.anchoredPosition = new (0, Mathf.Round(Mathf.Min(dragStart.y, dragEnd.y)));
                                SelectionRect.sizeDelta = new (0, Mathf.Round(Mathf.Abs(dragStart.y - dragEnd.y)));
                            }
                            else
                            {
                                SelectionRect.anchorMin = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, Mathf.Min(timeStart, timeEnd)), 0);
                                SelectionRect.anchorMax = new (InverseLerpUnclamped(PeekRange.x, PeekRange.y, Mathf.Max(timeStart, timeEnd)), 1);
                                SelectionRect.anchoredPosition = SelectionRect.sizeDelta = new (0, 0);
                            }

                            break;
                        }
                        case TimelineDragMode.Timeline:
                            Chartmaker.main.SeekTo(metronome.ToSeconds(beatEnd));

                            if (PickerPanel.main.CurrentTimelinePickerMode is TimelinePickerMode.Cursor or TimelinePickerMode.Select or TimelinePickerMode.Delete)
                                break;
                            
                            switch (CurrentMode)
                            {
                                case TimelineMode.LaneSteps:
                                case TimelineMode.Timing:
                                    if (isDragged)
                                        Previewer.gameObject.SetActive(false);

                                    break;
                                case TimelineMode.Lanes:
                                    // Only get a new tail if we don't have one
                                    if (pseudoTail == null)
                                        pseudoTail = GetItemTail(-3280);
                                    
                                    PreviewerTail.gameObject.SetActive(true);

                                    RectTransform tailRectTransform = pseudoTail.rectTransform;

                                    // Convert world positions to local positions in ItemsHolder for normalization
                                    Vector2 previewerLocalPos = ItemsHolder.InverseTransformPoint(initialPreviewersPosition);
                                    Vector2 pointerLocalPos;

                                    RectTransformUtility.ScreenPointToLocalPointInRectangle(
                                        ItemsHolder,
                                        eventData.position,
                                        eventData.pressEventCamera,
                                        out pointerLocalPos
                                    );

                                    // Get normalized positions
                                    float previewerNormalizedX = Mathf.InverseLerp(0, ItemsHolder.rect.width, previewerLocalPos.x);
                                    float pointerNormalizedX = Mathf.InverseLerp(0, ItemsHolder.rect.width, pointerLocalPos.x);

                                    // Set anchors to stretch between the two points
                                    float minX = Mathf.Min(previewerNormalizedX, pointerNormalizedX);
                                    float maxX = Mathf.Max(previewerNormalizedX, pointerNormalizedX);

                                    tailRectTransform.anchorMin = new Vector2(minX, 1);
                                    tailRectTransform.anchorMax = new Vector2(maxX, 1);
                                    tailRectTransform.sizeDelta = new Vector2(0, 20);
                                    tailRectTransform.position  = new Vector3(tailRectTransform.position.x, Previewer.gameObject.transform.position.y, tailRectTransform.position.z);

                                    if (eventData.position.x < initialPreviewersPosition.x)
                                    {
                                        Previewer.gameObject.transform.position = new Vector3(eventData.position.x, Previewer.gameObject.transform.position.y, Previewer.gameObject.transform.position.z);
                                        PreviewerTail.gameObject.transform.position = initialPreviewersPosition;
                                    }
                                    else
                                    {
                                        Previewer.gameObject.transform.position = initialPreviewersPosition;
                                        PreviewerTail.gameObject.transform.position = new Vector3(eventData.position.x, Previewer.gameObject.transform.position.y, Previewer.gameObject.transform.position.z); // Make sure it's aligned with Previewer
                                    }
                                    break;
                                
                                case TimelineMode.HitObjects:
                                    // Only get a new tail if we don't have one
                                    if (pseudoTail == null)
                                        pseudoTail = GetItemTail(-3280);
                                    
                                    RectTransform hitTailRectTransform = pseudoTail.rectTransform;

                                    // Convert world positions to local positions in ItemsHolder for normalization
                                    Vector2 hitPreviewerLocalPos = ItemsHolder.InverseTransformPoint(initialPreviewersPosition);

                                    RectTransformUtility.ScreenPointToLocalPointInRectangle(
                                        ItemsHolder,
                                        eventData.position,
                                        eventData.pressEventCamera,
                                        out pointerLocalPos
                                    );

                                    // Get normalized positions
                                    float hitPreviewerNormalizedX = Mathf.InverseLerp(0, ItemsHolder.rect.width, hitPreviewerLocalPos.x);
                                    float hitPointerNormalizedX = Mathf.InverseLerp(0, ItemsHolder.rect.width, pointerLocalPos.x);

                                    // Set anchors to stretch between the two points
                                    float hitMinX = Mathf.Min(hitPreviewerNormalizedX, hitPointerNormalizedX);
                                    float hitMaxX = Mathf.Max(hitPreviewerNormalizedX, hitPointerNormalizedX);

                                    hitTailRectTransform.anchorMin = new Vector2(hitMinX, 1);
                                    hitTailRectTransform.anchorMax = new Vector2(hitMaxX, 1);
                                    PreviewerTail.gameObject.transform.position *= new Vector3Frag(y: GetHitPreviewWorldY(dragEnd.y));

                                    hitTailRectTransform.sizeDelta = new Vector2(0, PreviewerTail.GetComponent<RectTransform>().rect.height);;
                                    hitTailRectTransform.position  *= new Vector3Frag(y: PreviewerTail.gameObject.transform.position.y);
                                    
                                    if (eventData.position.x < initialPreviewersPosition.x)
                                        PreviewerTail.gameObject.transform.position *= new Vector3Frag(x: eventData.position.x);
                                    break;

                                case TimelineMode.Storyboard:
                                {
                                    if (InspectorPanel.main.CurrentObject is not Storyboardable sbThing)
                                        break;

                                    // Only get a new tail if we don't have one
                                    if (pseudoTail == null)
                                        pseudoTail = GetItemTail(-3280);

                                    RectTransform sbTailRectTransform = pseudoTail.rectTransform;

                                    // Convert world positions to local positions in ItemsHolder for normalization
                                    Vector2 sbPreviewerLocalPos = ItemsHolder.InverseTransformPoint(initialPreviewersPosition);

                                    RectTransformUtility.ScreenPointToLocalPointInRectangle(
                                        ItemsHolder,
                                        eventData.position,
                                        eventData.pressEventCamera,
                                        out Vector2 sbPointerLocalPos
                                    );

                                    // Get normalized positions
                                    float sbPreviewerNormalizedX = Mathf.InverseLerp(0, ItemsHolder.rect.width, sbPreviewerLocalPos.x);
                                    float sbPointerNormalizedX = Mathf.InverseLerp(0, ItemsHolder.rect.width, sbPointerLocalPos.x);

                                    // Set anchors to stretch between the two points
                                    sbTailRectTransform.anchorMin = new Vector2(Mathf.Min(sbPreviewerNormalizedX, sbPointerNormalizedX), 1);
                                    sbTailRectTransform.anchorMax = new Vector2(Mathf.Max(sbPreviewerNormalizedX, sbPointerNormalizedX), 1);
                                    sbTailRectTransform.sizeDelta = new Vector2(0, 20);

                                    // Place the preview on the row the timestamp will actually be created on, using the
                                    // same geometry as committed tails so it clips against TailsHolder identically
                                    int sbRow = GetTimestampRow(sbThing.timestampTypes, dragEnd.y);
                                    sbTailRectTransform.anchoredPosition = new Vector2(0, -24 * (sbRow - ScrollOffset) - 6);

                                    // The creation path drops a timestamp that would overlap one already on the row,
                                    // so the preview says as much while the drag is still running rather than
                                    // letting go and leaving nothing behind
                                    pseudoTail.color = IsTimestampRangeBlocked(sbThing, sbRow, beatStart, beatEnd)
                                        ? Themer.main.Keys["DangerHighlighted"] : ItemTailSample.color;

                                    // Keep the endpoint marker on the same row as the tail it terminates
                                    PreviewerTail.gameObject.transform.position *= new Vector3Frag(y: sbTailRectTransform.position.y);

                                    if (eventData.position.x < initialPreviewersPosition.x)
                                        PreviewerTail.gameObject.transform.position *= new Vector3Frag(x: eventData.position.x);
                                    break;
                                }
                            }
                            
                            break;
                    }
                    return;
                }

                // Slider dragging

                if (localPos(TimeSliderHolder, out Vector2 localMousePos))
                {
                    float sliderWidth = TimeSliderHolder.rect.width;
                    if (dragMode == TimelineDragMode.SeekBarRightClick)
                    {
                        time = (localMousePos.x / sliderWidth + TimeSliderHolder.pivot.x) * width + limit.x;
                    }
                    else
                    {
                        time = ((localMousePos - dragStart).x / sliderWidth + TimeSliderHolder.pivot.x) * width + limit.x;
                    }
                }
                else
                    return;
            
                switch (dragMode)
                {
                    case TimelineDragMode.SeekBarRightClick:
                    case TimelineDragMode.CurrentTime:
                    {
                        chartmaker.SeekTo(time);
                        break;
                    }
                    case TimelineDragMode.PeekRange:
                    {
                        float mid = (PeekRange.x + PeekRange.y) / 2;
                        float offset = Mathf.Clamp(time - mid, limit.x - PeekRange.x, limit.y - PeekRange.y);
                        PeekRange.x += offset;
                        PeekRange.y += offset;
                        break;
                    }
                    case TimelineDragMode.PeekStart:
                        PeekRange.x = Mathf.Clamp(time, limit.x, PeekRange.y); break;
                    case TimelineDragMode.PeekEnd:
                        PeekRange.y = Mathf.Clamp(time, PeekRange.x, limit.y); break;
                }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (isDragged)
                return;

            Metronome metronome = Chartmaker.main.CurrentSong.Timing;
            if (eventData.button == PointerEventData.InputButton.Right && IsTimelineDragging())
            {
                Chartmaker.main.SeekTo(metronome.ToSeconds(beatStart));
            }
            
            OnEndDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (dragMode == TimelineDragMode.DurationDrag)
            {
                EndDragDuration();
            }
            else if (DraggingItem != null) 
            {
                // The commit re-renders through OnHistoryDo, so the preview state has to be cleared first
                // or that pass stacks the previewed offset on top of the value it just wrote.
                IList dragged = DraggingItem;
                int   rowDelta = DragRowDelta;
                float positionDelta = DragPositionDelta;
                bool  blocked = DragVerticalBlocked;

                DraggingItem = null;
                DragRowDelta = 0;
                DragPositionDelta = 0;
                DragVerticalBlocked = false;

                // Same reason the fields above are cleared first: the commit renders through OnHistoryDo, and an
                // overlay still standing at that point would stack on the value it just wrote.
                PlayerView.main.ClearHitPositionPreview();

                CommitVerticalDrag(dragged, rowDelta, positionDelta, blocked);
            }
            else
            {
                switch (dragMode)
                {
                    case TimelineDragMode.Select:
                    {
                        Metronome metronome = Chartmaker.main.CurrentSong.Timing;
                        float beatStart = metronome.ToBeat(Mathf.Min(timeStart, timeEnd));
                        float beatEnd = metronome.ToBeat(Mathf.Max(timeEnd, timeStart));

                        IList list = null;

                        switch (CurrentMode)
                        {
                            case TimelineMode.Storyboard:
                            {
                                if (InspectorPanel.main.CurrentObject is not Storyboardable thing)
                                    break;

                                TimestampType[] types = thing.timestampTypes;
                                Storyboard storyboard = thing.Storyboard;

                                int yStart = Mathf.FloorToInt(Mathf.Clamp((ItemsHolder.rect.height - Mathf.Max(dragStart.y, dragEnd.y) - 3) / 24, 0, TimelineHeight - 1)) + ScrollOffset;
                                int yEnd = Mathf.FloorToInt(Mathf.Clamp((ItemsHolder.rect.height - Mathf.Min(dragStart.y, dragEnd.y) - 3) / 24, 0, TimelineHeight - 1)) + ScrollOffset;

                                list = storyboard.Timestamps.FindAll(x =>
                                {
                                    int index = Array.FindIndex(types, y => x.ID == y.ID);
                                    return x.Offset >= beatStart && x.Offset <= beatEnd && index >= yStart && index <= yEnd;
                                });
                            }
                                break;

                            case TimelineMode.Timing:
                                list = Chartmaker.main.CurrentSong.Timing.Stops.FindAll(x => x.Offset >= timeStart && x.Offset <= timeEnd); break;
                            case TimelineMode.Lanes:
                            {
                                if (Chartmaker.main.CurrentChart == null)
                                    break;

                                list = GetLanesInTimeline().FindAll(x => x.LaneSteps[0].Offset >= beatStart && x.LaneSteps[0].Offset <= beatEnd);

                                break;
                            }

                            case TimelineMode.LaneSteps:
                            {
                                if (InspectorPanel.main.CurrentHierarchyObject is not Lane lane) break;

                                list = lane.LaneSteps.FindAll(x => x.Offset >= beatStart && x.Offset <= beatEnd);
                                break;
                            }

                            case TimelineMode.HitObjects:
                            {
                                if (InspectorPanel.main.CurrentHierarchyObject is not Lane lane)
                                    break;

                                float vpStart = .5f - VerticalScale * .5f + VerticalOffset;
                                float vpEnd = .5f + VerticalScale * .5f + VerticalOffset;

                                float yStart = Mathf.Lerp(vpStart, vpEnd, Mathf.Clamp01(1 - (Mathf.Max(dragStart.y, dragEnd.y) - 4) / (ItemsHolder.rect.height - 8)));
                                float yEnd = Mathf.Lerp(vpStart, vpEnd, Mathf.Clamp01(1 - (Mathf.Min(dragStart.y, dragEnd.y) - 4) / (ItemsHolder.rect.height - 8)));

                                list = lane.Objects.FindAll(x => x.Offset >= beatStart && x.Offset <= beatEnd && x.Position <= yEnd && x.Position + x.Length >= yStart);

                                break;
                            }
                        }

                        if (list?.Count >= 2)
                            InspectorPanel.main.SetObject(list);
                        else if (list?.Count == 1)
                            InspectorPanel.main.SetObject(list[0]);
                        break;
                    }
                    case TimelineDragMode.Timeline:
                    {
                        if (!Chartmaker.main.IsPlaying)
                        {
                            TimelinePickerMode pickMode = PickerPanel.main.CurrentTimelinePickerMode;
                    
                            Metronome metronome = Chartmaker.main.CurrentSong.Timing;

                            float density = (PeekRange.y - PeekRange.x) * metronome.GetStop(timeEnd, out _).BPM / TicksHolder.rect.width / 8;
                            float factor = Mathf.Floor(Mathf.Log(density, SeparationFactor));
                            float step = Mathf.Pow(SeparationFactor, factor + 1);
                            float beat = Mathf.Round(metronome.ToBeat(timeEnd) / step) * step;

                            switch (pickMode) 
                            {
                                case TimelinePickerMode.Timestamp:
                                {
                                    if (InspectorPanel.main.CurrentObject is not Storyboardable thing) 
                                        break;

                                    TimestampType[] types = thing.timestampTypes;
                                    Storyboard storyboard = thing.Storyboard;
                                    TimestampType type = types[GetTimestampRow(types, dragEnd.y)];
                            
                                    Timestamp ts = new Timestamp {
                                        ID = type.ID,
                                        Offset = (BeatPosition)(isDragged ? Mathf.Min(beatStart, beatEnd) : beatStart),
                                        Duration = isDragged ? Mathf.Abs(beatStart - beatEnd) : 0,
                                        Target = type.StoryboardGetter(thing.GetStoryboardableObject(isDragged ? Mathf.Min(beatStart, beatEnd) : beatStart)),
                                    };
                                    if (storyboard.Timestamps.FindIndex(
                                            x => x.ID == ts.ID && (
                                                (x.Offset < ts.Offset + ts.Duration && ts.Offset < x.Offset + x.Duration)
                                                || (x.Duration == 0 && ts.Duration == 0 && Mathf.Approximately(x.Offset, ts.Offset))
                                            )
                                        ) < 0) Chartmaker.main.AddItem(ts);
                                }
                                    break;
                                case TimelinePickerMode.BPMStop:
                                {
                                    if (isDragged) break;

                                    BPMStop baseStop = Chartmaker.main.CurrentSong.Timing.GetStop(timeStart, out _);

                                    Chartmaker.main.AddItem(new BPMStop(baseStop.BPM, timeStart) { Signature = baseStop.Signature });

                                    break;
                                }
                                case TimelinePickerMode.Lane:
                                {
                                    Lane lane = new Lane
                                    {
                                        Position = new(0, -4, 0)
                                    };
                                    
                                    switch (InspectorPanel.main.CurrentHierarchyObject)
                                    {
                                        case Lane adjacentLane:
                                            lane.Group = adjacentLane.Group;
                                            lane.GroupUuid = adjacentLane.GroupUuid;
                                            break;
                                        case LaneGroup parent:
                                            lane.Group = parent.Name;
                                            lane.GroupUuid = parent.UUID;
                                            break;
                                    }

                                    lane.LaneSteps.Add(new LaneStep
                                    {
                                        StartPointPosition = new(-8, 0),
                                        EndPointPosition = new(8, 0),
                                        Offset = (BeatPosition)(isDragged ? Math.Min(beatStart, beatEnd) : beatStart)
                                    });

                                    lane.LaneSteps.Add(new LaneStep
                                    {
                                        StartPointPosition = new(-8, 0),
                                        EndPointPosition = new(8, 0),
                                        Offset = (BeatPosition)(isDragged ? Math.Max(beatStart, beatEnd) : beatStart + 1),
                                    });

                                    Chartmaker.main.AddItem(lane);
                                    break;
                                }
                                case TimelinePickerMode.LaneStep:
                                {
                                    if (isDragged) break;

                                    if (InspectorPanel.main.CurrentHierarchyObject is not Lane lane) break;

                                    LanePosition basePos = ((Lane)lane.GetStoryboardableObject(timeEnd)).GetLanePosition(timeStart, timeStart, metronome);

                                    LaneStep baseStep = new()
                                    {
                                        StartPointPosition = basePos.StartPosition,
                                        EndPointPosition = basePos.EndPosition,
                                        Offset = (BeatPosition)(isDragged ? beatEnd : beatStart),
                                    };

                                    Chartmaker.main.AddItem(baseStep);
                                    break;
                                }
                                case TimelinePickerMode.NormalHit or TimelinePickerMode.CatchHit:
                                {
                                    HitObject hit = new();

                                    if (!isDragged)
                                    {
                                        dragEnd = dragStart;
                                        beatEnd = beatStart;
                                    }

                                    float vpStart = .5f - VerticalScale * .5f + VerticalOffset;
                                    float vpEnd = .5f + VerticalScale * .5f + VerticalOffset;
                                    // Follows where the pointer is now rather than an extreme of the gesture, so a
                                    // vertical drag keeps moving the note instead of sticking at the end it passed.
                                    float yEnd = Mathf.Lerp(vpStart, vpEnd, Mathf.Round(Mathf.Clamp01(1 - (dragEnd.y - 4) / (ItemsHolder.rect.height - 8)) / .05f) * .05f);

                                    hit.Offset = (BeatPosition)Math.Min(beatStart, beatEnd);
                                    hit.HoldLength = Math.Abs(beatStart - beatEnd);
                                    hit.Length = Options.NewHitObjectLength;
                                    hit.Position = yEnd - hit.Length / 2;

                                    hit.Type = PickerPanel.main.CurrentTimelinePickerMode == TimelinePickerMode.CatchHit 
                                        ? HitObject.HitType.Catch : HitObject.HitType.Normal;

                                    if (hit.Offset < Chartmaker.main.EarliestHitOffset)
                                    {
                                        Chartmaker.main.Notify("Hit objects can't be placed before the song starts.");
                                        break;
                                    }

                                    Chartmaker.main.AddItem(hit);

                                    break;
                                }
                            }
                        }

                        break;
                    }
                }
                
            }

            Previewer.gameObject.SetActive(false);
            // Reset sprite in case it was Hit Object's context
            Previewer.Icon.sprite = LineIcon;
            
            PreviewerTail.gameObject.SetActive(false);

            if (pseudoTail != null)
            {
                Destroy(pseudoTail.gameObject);
                pseudoTail = null;
            }

            // A refused drop writes nothing, so no history event repaints for us, and the timeline only redraws
            // on demand - without this the discarded preview stays on screen until something else forces a pass
            UpdateItems();

            isDragged = false;
            dragMode = TimelineDragMode.None;
            SelectionRect.gameObject.SetActive(false);
        }

        public void OnScroll(PointerEventData eventData)
        {
            bool isShift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool isCtrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool isAlt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            Chartmaker chartmaker = Chartmaker.main;

            // Ctrl+Shift modifier = Vertical zoom
            if (isCtrl && isShift)
            {
                if (CurrentMode == TimelineMode.HitObjects)
                {
                    float zoom = Mathf.Pow(2, ResizeVelocity * -eventData.scrollDelta.y / 10f);
                    Options.VerticalScale = VerticalScale *= zoom;
                    Options.UpdateFields();
                }
                UpdateTimeline(true);
            }
            // Shift modifier = Vertical scroll
            else if (isShift)
            {
                if (CurrentMode == TimelineMode.HitObjects)
                {
                    Options.VerticalOffset = VerticalOffset += -eventData.scrollDelta.y * VerticalScale / 10;
                    Options.UpdateFields();
                }
                else 
                {
                    ScrollOffset = Mathf.Max(Mathf.Min(ScrollOffset + (int)Mathf.Sign(-eventData.scrollDelta.y), ItemHeight - TimelineHeight), 0);
                }
                UpdateTimeline(true);
                UpdateScrollbar();
            }
            // Ctrl modifier = Horizontal zoom
            else if (isCtrl)
            {
                float zoom = Mathf.Pow(2, ResizeVelocity * -eventData.scrollDelta.y / 10f);
                float center = GetPointerTimeAtTimeline(eventData);
                float currentXRange = PeekRange.x - (center - PeekRange.x) * (zoom - 1);
                float currentYRange = PeekRange.y - (center - PeekRange.y) * (zoom - 1);

                PeekRange.x = Mathf.Clamp(currentXRange, PeekLimit.x, PeekRange.y);
                PeekRange.y = Mathf.Clamp(currentYRange, PeekRange.x, PeekLimit.y);
            }
            // Alt modifier = Seek current time
            else if (isAlt || (Options.FollowSeekLine && chartmaker.IsPlaying))
            {

                Metronome metronome = chartmaker.CurrentSong.Timing;
                float bpm = metronome.GetStop(chartmaker.SongTime, out _).BPM;
                float density = (PeekRange.y - PeekRange.x) * bpm / TicksHolder.rect.width / 8;
                float factor = Mathf.Floor(Mathf.Log(density, SeparationFactor));
                float step = Mathf.Pow(SeparationFactor, factor + 1);

                float time = chartmaker.SongTime + (-eventData.scrollDelta.y * step / bpm * 240);
                chartmaker.SeekTo(time);
            }
            // No modifier = Horizontal scroll
            else
            {
                float offset = Mathf.Clamp(
                    (PeekRange.y - PeekRange.x) / TicksHolder.rect.width * 50 * -eventData.scrollDelta.y,
                    PeekLimit.x - PeekRange.x,
                    PeekLimit.y - PeekRange.y
                );

                PeekRange.x += offset;
                PeekRange.y += offset;
            }
        }

        public float GetPointerTimeAtTimeline(PointerEventData eventData)
        {
            Chartmaker chartmaker = Chartmaker.main;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(TimeSliderHolder, eventData.position, eventData.pressEventCamera, out Vector2 mousePosition))
            {
                return Mathf.Lerp(PeekRange.x, PeekRange.y, mousePosition.x / ItemsHolder.rect.width + .5f);
            }
            else
            {
                return chartmaker.SongTime;
            }
        }

        public void RightClickItem(TimelineItem item)
        {
            static string KeyOf(string id) => KeyboardHandler.main.Keybindings[id].Keybind.ToString();

            if (item.Lane != null) InspectorPanel.main.SetObject(item.Lane);
            InspectorPanel.main.SetObject(item.Item);
            ContextMenuHolder.main.OpenRoot(new ContextMenuList(
                new ContextMenuListAction("Cut", Chartmaker.main.Cut, KeyOf("ED:Cut"), 
                    icon: "Cut", _enabled: Chartmaker.main.CanCopy()),
                new ContextMenuListAction("Copy", Chartmaker.main.Copy, KeyOf("ED:Copy"), 
                    icon: "Copy", _enabled: Chartmaker.main.CanCopy()),
                new ContextMenuListAction("Paste <i>" + (Chartmaker.main.CanPaste() ? Chartmaker.GetItemName(Chartmaker.main.ClipboardItem) : ""), Chartmaker.main.Paste, KeyOf("ED:Paste"), 
                    icon: "Paste", _enabled: Chartmaker.main.CanPaste()),
                new ContextMenuListSeparator(),
                new ContextMenuListAction("Delete", () => KeyboardHandler.main.Keybindings["ED:Delete"].Invoke(), KeyOf("ED:Delete"), 
                    _enabled: Chartmaker.main.CanCopy())
            ), (RectTransform)item.transform, ContextMenuDirection.Cursor);
        }

        public void SelectAdjacent(int direction)
        {
            IList targetList = InspectorPanel.main.CurrentTimestamp?.Count > 0 
                ? ((Storyboardable)InspectorPanel.main.CurrentObject).Storyboard.Timestamps : InspectorPanel.main.CurrentObject switch 
                {
                    BPMStop => Chartmaker.main.CurrentSong.Timing.Stops,
                    Lane => GetLanesInTimeline(),
                    LaneStep => ((Lane)InspectorPanel.main.CurrentHierarchyObject).LaneSteps,
                    HitObject => ((Lane)InspectorPanel.main.CurrentHierarchyObject).Objects,
                    _ => null,
                };
        
            if (targetList == null) 
                return;

            object currentObj = InspectorPanel.main.CurrentTimestamp?.Count > 0 
                ? InspectorPanel.main.CurrentTimestamp : InspectorPanel.main.CurrentObject;
      
            if (currentObj is IList curObjList) 
                currentObj = curObjList[direction > 0 ? ^1 : 0];

            int index = targetList.IndexOf(currentObj) + direction;
        
            if (index >= 0 && index < targetList.Count) 
                InspectorPanel.main.SetObject(targetList[index]);
        }

        #endregion

        #region Toolbar Interactivity

        public void ShowEditHistory()
        {
            ChartmakerHistory history = Chartmaker.main.History;
            ContextMenuList list = new();
            IChartmakerAction[] ahead = history.ActionsAhead.ToArray();
            IChartmakerAction[] behind = history.ActionsBehind.ToArray();

            if (ahead.Length == 0 && behind.Length == 0)
            {
                list.Items.Add(new ContextMenuListAction("No edit history", () => {}, _enabled: false));
            }
            else 
            {
                if (ahead.Length != 0) for (int a = Mathf.Min(ahead.Length, 10) - 1; a >= 0; a--)
                {
                    int A = a;
                    list.Items.Add(new ContextMenuListAction(ahead[a].GetName(), () => Chartmaker.main.Redo(A + 1), icon: "Redo"));
                }
                else 
                    list.Items.Add(new ContextMenuListAction("Nothing to Redo", () => {}, _enabled: false));

                list.Items.Add(new ContextMenuListSeparator());

                if (behind.Length != 0) for (int a = 0; a < Mathf.Min(behind.Length, 10); a++)
                {
                    int A = a;
                    list.Items.Add(new ContextMenuListAction(behind[a].GetName(), () => Chartmaker.main.Undo(A + 1), icon: "Undo"));
                }
                else 
                    list.Items.Add(new ContextMenuListAction("Nothing to Undo", () => {}, _enabled: false));
            }

            ContextMenuHolder.main.OpenRoot(list, EditHistoryHolder, ContextMenuDirection.Up);
        }

        public void OnResizerDrag()
        {
            float scale = Chartmaker.main.ChartmakerCanvas.scaleFactor;
            ResizeTimeline(Input.mousePosition.y / scale, false);
        }
        public void OnResizerEndDrag()
        {
            float scale = Chartmaker.main.ChartmakerCanvas.scaleFactor;
            ResizeTimeline(Input.mousePosition.y / scale);
        }

        public float SnapTimeline(float height)
        {
            return height < 84 ? 52 : Mathf.Max(Mathf.Round((height - 80) / 24) * 24 + 92, 116);
        }
    
        public void ResizeTimeline(float height, bool snap = true)
        {
            float scale = Chartmaker.main.ChartmakerCanvas.scaleFactor;

            float maxHeight = SnapTimeline(Screen.height / scale * 0.5f);
            height = Mathf.Round(Mathf.Clamp(height, 52, maxHeight));
        
            if (snap)
                height = SnapTimeline(height);
       
            Chartmaker.main.TimelineHolder.anchoredPosition = new(
                Chartmaker.main.TimelineHolder.sizeDelta.x, 
                -Mathf.Pow(Mathf.Max(116 - height, 0) / 64, 2) * 32
            );
       
            Chartmaker.main.TimelineHolder.sizeDelta = new (
                Chartmaker.main.TimelineHolder.sizeDelta.x, 
                height - Chartmaker.main.TimelineHolder.anchoredPosition.y
            );
       
            Chartmaker.main.MainViewHolder.sizeDelta = new (Chartmaker.main.MainViewHolder.sizeDelta.x, - 33 - height);
        
            Chartmaker.main.PickerHolder.sizeDelta = new (
                Chartmaker.main.PickerHolder.sizeDelta.x, 
                -32 - Chartmaker.main.TimelineHolder.anchoredPosition.y + Chartmaker.main.PickerHolder.anchoredPosition.y
            );
      
            CurrentTimeCoonectorGroup.alpha = PeekSliderGroup.alpha = BlockerTextGroup.alpha =
                1 + Chartmaker.main.TimelineHolder.anchoredPosition.y / 32;
       
            TimelineHeight = height <= 52 ? 0 : Mathf.Max(Mathf.RoundToInt((height - 92) / 24), 1);
      
            if (snap) 
            {
                if (TimelineHeight > 0) TimelineRestoreHeight = TimelineHeight;
                UpdateTabs();
            }
      
            UpdateTimeline(true);
            UpdateScrollbar();
      
            PlayerView.main.Update();
            PlayerView.main.UpdateObjects();
        }
    
        public void Collapse()
        {
            TimelineRestoreHeight = TimelineHeight;
            ResizeTimeline(60);
        }
    
        public void Restore()
        {
            if (TimelineHeight <= 0) ResizeTimeline(TimelineRestoreHeight * 24 + 92);
            PlayerView.main.IsMaximised = false;
        }

        #endregion
    }

    public enum TimelineMode
    {
        Storyboard,
        Timing,
        Lanes,
        LaneSteps,
        HitObjects,
    }

    public enum TimelineDragMode
    {
        None = 0,

        CurrentTime       = 2,
        PeekRange         = 4,
        PeekStart         = 6,
        PeekEnd           = 8,
        SeekBarRightClick = 10,

        TimelineDrag = 1,
        Timeline     = 3,
        Select       = 5,
        ItemDrag     = 7,
        DurationDrag = 9,
    }

    public enum FrequencyScale
    {
        Linear,
        Logarithmic,
        Mel,
        Bark,
    }

    public enum LaneFilterMode 
    {
        All,
        HierarchyVisible,
    }
}