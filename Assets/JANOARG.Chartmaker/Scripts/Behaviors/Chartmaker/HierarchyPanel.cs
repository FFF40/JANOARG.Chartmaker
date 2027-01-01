using System;
using System.Collections;
using System.Collections.Generic;
using JANOARG.Chartmaker.Data.Chartmaker;
using JANOARG.Chartmaker.Data.Chartmaker.Actions;
using JANOARG.Chartmaker.UI;
using JANOARG.Chartmaker.UI.ContextMenu;
using JANOARG.Chartmaker.UI.Cursor;
using JANOARG.Chartmaker.UI.Modal;
using JANOARG.Chartmaker.UI.Modal.ModalTypes;
using JANOARG.Chartmaker.UI.NativeUI;
using JANOARG.Shared.Data.ChartInfo;
using JANOARG.Chartmaker.Utils;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using JANOARG.Shared.Utils;
using JANOARG.Chartmaker.Utils.NativeAPI;
using System.Linq;

namespace JANOARG.Chartmaker.Behaviors.Chartmaker
{
    public class HierarchyPanel : MonoBehaviour
    {
        public static HierarchyPanel main;

        [Space]
        public bool IsCollapsed;
        public HierarchyMode CurrentMode;
        public RectTransform PanelHolder;
        [Space]
        public Button HierarchyTabButton;
        public Button CollapserButton;
        [Space]
        public Sprite[] Icons;
        [Space]
        public HierarchyItemHolder HolderSample;
        public RectTransform             HolderParent;
        public CanvasGroup               HolderGroup;
        public LayoutGroup               HolderLayoutGroup;
        List<HierarchyItem>              Items   = new();
        public List<HierarchyItemHolder> Holders = new();
        [Space]
        public RectTransform DragIntoIndicator;
        public RectTransform DragBetweenIndicator;
        [Space]
        public TMP_InputField SearchField;
        public Button SearchButton;
        public Image  SearchIcon;
        public Image  SearchClearIcon;

        List<HierarchyItem> GroupItems = new();

        public void Awake()
        {
            main = this;
        }

        public void Start()
        {
            DragIntoIndicator.gameObject.SetActive(false);
            DragBetweenIndicator.gameObject.SetActive(false);
        }

        public void SetMode(HierarchyMode mode)
        {
            if (mode == HierarchyMode.Chart && Chartmaker.main.CurrentChart == null) return;
            CurrentMode = mode;
            InspectorPanel.main.SetObject(null);
            InformationBar.main.UpdateButtonActivity();
            PlayerView.main.UpdateObjects();
            InitHierarchy();
        }

        public void InitHierarchy() 
        {
            Items.Clear();
            foreach (var item in Holders) Destroy(item.gameObject);
            Holders.Clear();
            GroupItems.Clear();

            switch (CurrentMode)
            {
                case HierarchyMode.PlayableSong:
                {
                    PlayableSong song = Chartmaker.main.CurrentSong;
                    HierarchyItem songItem;
                    Items.Add(songItem = new () 
                    {
                        Name = "Playable Song",
                        Type = HierarchyItemType.PlayableSong,
                        Target = song,
                        Expanded = true,
                    });
            
                    HierarchyItem coverItem;
                    songItem.Children.Add(coverItem = new HierarchyItem 
                    {
                        Name = "Cover",
                        Type = HierarchyItemType.Cover,
                        Target = song.Cover,
                    });

                    break;
                }
            
                case HierarchyMode.Chart:
                {
                    if (Chartmaker.main.CurrentChart != null) 
                    {
                        Chart chart = Chartmaker.main.CurrentChart;
                        HierarchyItem chartItem;
                        Items.Add(chartItem = new () 
                        {
                            Name = "Chart",
                            Type = HierarchyItemType.Chart,
                            Target = chart,
                            Expanded = true,
                        });

                        chartItem.Children.Add(new HierarchyItem 
                        {
                            Name = "Camera",
                            Type = HierarchyItemType.Camera,
                            Target = chart.Camera
                        });

                        HierarchyItem paletteItem;
                        chartItem.Children.Add(paletteItem = new () 
                        {
                            Name = "Palette",
                            Type = HierarchyItemType.Palette,
                            Target = chart.Palette
                        });

                        HierarchyItem worldItem;
                        chartItem.Children.Add(worldItem = new ()
                        {
                            Name = "World",
                            Type = HierarchyItemType.World
                        });
                    }

                    break;
                }
            }
            UpdateHierarchy();
        }

        public void UpdateHierarchy()
        {
            switch (CurrentMode)
            {
                case HierarchyMode.PlayableSong:
                {
                    PlayableSong song = Chartmaker.main.CurrentSong;

                    HierarchyItem coverItem = Items[0].Children[0];
                    coverItem.Children.Clear();
        
                    foreach (CoverLayer layer in song.Cover.Layers)
                    {
                        HierarchyItem item = new ()
                        {
                            Name = layer.Target,
                            Type = HierarchyItemType.CoverLayer,
                            Target = layer,
                        };

                        coverItem.Children.Add(item);
                    }

                    break;
                }
            
                case HierarchyMode.Chart:
                {
                    Chart chart = Chartmaker.main.CurrentChart;

                    if (chart != null)
                    {
                        HierarchyItem paletteItem = Items[0].Children[1];
                        paletteItem.Children.Clear();
                    
                        int index = 0;
                    
                        foreach (LaneStyle style in chart.Palette.LaneStyles)
                        {
                            HierarchyItem item = new ()
                            {
                                Name = string.IsNullOrWhiteSpace(style.Name) ? ("Lane Style " + index) : style.Name,
                                Type = HierarchyItemType.LaneStyle,
                                Target = style,
                            };
                            paletteItem.Children.Add(item);
                            index++;
                        }
                    
                        index = 0;
                        foreach (HitStyle style in chart.Palette.HitStyles)
                        {
                            HierarchyItem item = new () {
                                Name = string.IsNullOrWhiteSpace(style.Name) ? ("Hit Style " + index) : style.Name,
                                Type = HierarchyItemType.HitStyle,
                                Target = style,
                            };
                            paletteItem.Children.Add(item);
                            index++;
                        }

                        HierarchyItem worldItem = Items[0].Children[2];
                        worldItem.Children.Clear();

                        // Add lane groups — parallel list matching chart.Groups indices.
                        // Duplicates get their own HierarchyItems with (n) suffix, same as PlayerView.
                        // Expanded state belongs to the group, not to its position in the list.
                        // Carrying it over by index meant deleting a group shifted every later
                        // group's state onto its neighbour, so unrelated trees sprang open.
                        Dictionary<LaneGroup, bool> wasExpanded = new();

                        foreach (HierarchyItem old in GroupItems)
                            if (old.Target is LaneGroup oldGroup)
                                wasExpanded[oldGroup] = old.Expanded;

                        List<HierarchyItem> newGroupItems = new();
                        for (int gi = 0; gi < chart.Groups.Count; gi++)
                        {
                            LaneGroup group = chart.Groups[gi];

                            // Names are already deduplicated in-place by PlayerView on load,
                            // so group.Name is safe to use directly as the display name.
                            newGroupItems.Add(new HierarchyItem
                            {
                                Name = group.Name,
                                Type = HierarchyItemType.LaneGroup,
                                Target = group,
                                Expanded = wasExpanded.TryGetValue(group, out bool e) && e,
                            });
                        }

                        GroupItems = newGroupItems;

                        // Resolve parent hierarchy using UUID.
                        for (int gi = 0; gi < chart.Groups.Count; gi++)
                        {
                            LaneGroup data = chart.Groups[gi];
                            int parentIdx = data.GroupUuid != 0
                                ? chart.Groups.FindIndex(g => g.UUID == data.GroupUuid)
                                : -1;
                            if (parentIdx >= 0)
                            {
                                GroupItems[parentIdx].Children.Add(GroupItems[gi]);
                                continue;
                            }
                            worldItem.Children.Add(GroupItems[gi]);
                        }

                        // Add lanes — resolve by UUID.
                        foreach (Lane lane in chart.Lanes)
                        {
                            HierarchyItem item = new () {
                                Name = string.IsNullOrWhiteSpace(lane.Name) ? "Lane" : lane.Name,
                                Subname = lane.LaneSteps[0].Offset + "~" + lane.LaneSteps[^1].Offset,
                                Type = HierarchyItemType.Lane,
                                Target = lane,
                            };

                            int groupIdx = lane.GroupUuid != 0
                                ? chart.Groups.FindIndex(g => g.UUID == lane.GroupUuid)
                                : -1;
                            if (groupIdx >= 0)
                                GroupItems[groupIdx].Children.Add(item);
                            else
                                worldItem.Children.Add(item);
                        }
                    }
                    break;
                }
            }

            UpdateHolders();
        }

        public void UpdateHolders () 
        {
            int count = 0;

            if (string.IsNullOrWhiteSpace(SearchField.text)) 
            {
                void AddHolder(HierarchyItem item, int indent)
                {
                    if (!HierarchyFiltersPanel.main.GetVisibility(item.Type, HierarchyContext.Hierarchy))
                        return;

                    HierarchyItemHolder holder;
                    
                    if (count >= Holders.Count) 
                    {
                        holder = Instantiate(HolderSample, HolderParent);
                        Holders.Add(holder);
                    }
                    else 
                        holder = Holders[count];
                    
                    count++;

                    holder.SetItem(item, indent);
                    holder.Icon.sprite = Icons[(int)item.Type];
                    holder.ExpandButton.gameObject.SetActive(item.Children.Count > 0);

                    if (item.Expanded)
                        foreach (var child in item.Children) 
                            AddHolder(child, indent + 1);
                }

                foreach (var item in Items) 
                    AddHolder(item, 0);
            }
            else 
            {
                void AddHolder(HierarchyItem item) 
                {
                    if (item.Name.ContainsInsensitive(SearchField.text) 
                        && HierarchyFiltersPanel.main.GetVisibility(item.Type, HierarchyContext.SearchResult)
                       )
                    {
                        HierarchyItemHolder holder;
                        if (count >= Holders.Count) 
                        {
                            holder = Instantiate(HolderSample, HolderParent);
                            Holders.Add(holder);
                        }
                        else
                            holder = Holders[count];
                        
                        count++;

                        holder.SetItem(item, 0);
                        holder.Icon.sprite = Icons[(int)item.Type];
                        holder.ExpandButton.gameObject.SetActive(false);
                    }

                    foreach (var child in item.Children) AddHolder(child);
                }

                foreach (var item in Items)
                    AddHolder(item);
            }

            while (count < Holders.Count) 
            {
                Destroy(Holders[count].gameObject);
                Holders.RemoveAt(count);
            }

            UpdateHolderSelection();
        }

        public void UpdateHolderSelection()
        {
            foreach (var holder in Holders)
            {
                bool hasTarget       = holder.Target.Target != null;
                bool isInList        = InspectorPanel.main.CurrentHierarchyObject is IList list && list.Contains(holder.Target.Target);
                bool isDirectMatch   = holder.Target.Target == InspectorPanel.main.CurrentHierarchyObject;

                holder.SelectedBackground.SetActive(hasTarget && (isInList || isDirectMatch));;
            }
        }

        private float         lastClickTime        = 0f;
        private float         doubleClickThreshold = 0.3f; // 300ms threshold
        private HierarchyItem lastClickedItem      = null;

        public void Select(HierarchyItem item) 
        {
            if (isDragging) return;

            float timeSinceLastClick = Time.unscaledTime - lastClickTime;
    
            // Check if it's a double-click on the same item
            if (timeSinceLastClick <= doubleClickThreshold && lastClickedItem == item)
            {
                OnDoubleClick(item);
                lastClickTime = 0f; // Reset to prevent triple-click registering as another double-click
                lastClickedItem = null;
            }
            else
            {
                // Single click
                if (item.Target != null) InspectorPanel.main.SetObject(item.Target);
        
                lastClickTime = Time.unscaledTime;
                lastClickedItem = item;
            }
        }

        private void OnDoubleClick(HierarchyItem item)
        {
            UnityEngine.Debug.Log("Double Click " + item.Target);

            float? targetTime = null;
            object targetObject = null;

            switch (item.Target)
            {
                case Lane lane when lane.LaneSteps == null || lane.LaneSteps.Count == 0:
                    UnityEngine.Debug.LogWarning($"Lane {lane.Name} has no steps to seek to");
                    return;
                
                case Lane lane:
                    targetTime = Chartmaker.main.CurrentSong.Timing.ToSeconds(lane.LaneSteps[0].Offset);
                    targetObject = item.Target;

                    break;
                
                case LaneGroup group:
                {
                    ulong groupUuid = group.UUID;
                    Lane[] lanes = Chartmaker.main.CurrentChart.Lanes.FindAll(
                        qLane => groupUuid != 0 && qLane.GroupUuid == groupUuid).ToArray();
                    float lowestSec = float.MaxValue;
                    Lane candidateLane = null;
                
                    foreach (Lane childLane in lanes)
                    {
                        if (childLane.LaneSteps == null || childLane.LaneSteps.Count == 0)
                            continue;
                        float head = Chartmaker.main.CurrentSong.Timing.ToSeconds(childLane.LaneSteps[0].Offset);

                        if (!(head < lowestSec)) 
                            continue;

                        lowestSec = head;
                        candidateLane = childLane;
                    }
                
                    if (candidateLane == null)
                    {
                        UnityEngine.Debug.LogWarning($"LaneGroup {group.Name} has no valid lanes to seek to");
                        return;
                    }
                
                    targetTime = lowestSec;
                    targetObject = candidateLane;

                    break;
                }
            }

            // Common seeking logic
            if (targetTime.HasValue)
            {
                SeekToTime(targetTime.Value, targetObject);
            }
        }

        private void SeekToTime(float time, object inspectorTarget)
        {
            Chartmaker.main.SeekTo(time);

            InspectorPanel.main.SetObject(inspectorTarget);
    
            float viewWidth = TimelinePanel.main.PeekRange.y - TimelinePanel.main.PeekRange.x;
            float newStart = time - (viewWidth / 2f);
            float offset = newStart - TimelinePanel.main.PeekRange.x;
            offset = Mathf.Clamp(
                offset,
                TimelinePanel.main.PeekLimit.x - TimelinePanel.main.PeekRange.x,
                TimelinePanel.main.PeekLimit.y - TimelinePanel.main.PeekRange.y
            );

            TimelinePanel.main.PeekRange.x += offset;
            TimelinePanel.main.PeekRange.y += offset;
            TimelinePanel.main.UpdateTimeline(true);
    
            // Force update on next frame
            StartCoroutine(UpdatePlayerViewNextFrame());
    
            UnityEngine.Debug.Log($"Seeked to {time:F2}s");
        }

        private IEnumerator UpdatePlayerViewNextFrame()
        {
            yield return null; // Wait one frame
            PlayerView.main.Update();
        }
        
        public void SelectAdjacent(int direction)
        {
            if (isDragging) return;

            int i = Holders.FindIndex(x => x.SelectedBackground.activeSelf);
            if (i < 0) return;
            var a = Holders[i];
            for (i += direction; i >= 0 && i < Holders.Count; i += direction)
            {
                if (Holders[i].Target.Type == a.Target.Type) 
                {
                    InspectorPanel.main.SetObject(Holders[i].Target.Target);
                    break;
                }
            }
        }

        public void RightClickSelect(HierarchyItem item, HierarchyItemHolder holder) 
        {
            static string KeyOf(string id) => KeyboardHandler.main.Keybindings[id].Keybind.ToString();

            UnityEngine.Debug.Log("Right Click Select " + item.Target + " " + holder.Target);
            
            var newItems = GetItems(item.Target, item.Type);
            ContextMenuListItem addHierarchyList = newItems.Length > 0
                ? new ContextMenuListSublist("New", newItems)
                : new ContextMenuListAction("New", () => {}, _enabled: false);
            
            InspectorPanel.main.SetObject(item.Target);
            Chart currentChart = Chartmaker.main.CurrentChart;
            List<ContextMenuListItem> rootItems = new()
            {
                addHierarchyList,
                new ContextMenuListSeparator(),
                new ContextMenuListAction("Cut", Chartmaker.main.Cut, KeyOf("ED:Cut"), 
                    icon: "Cut", _enabled: Chartmaker.main.CanCopy()),
                new ContextMenuListAction("Copy", Chartmaker.main.Copy, KeyOf("ED:Copy"), 
                    icon: "Copy", _enabled: Chartmaker.main.CanCopy()),
                new ContextMenuListAction("Paste <i>" + (Chartmaker.main.CanPaste() ? Chartmaker.GetItemName(Chartmaker.main.ClipboardItem) : ""), Chartmaker.main.Paste, KeyOf("ED:Paste"), 
                    icon: "Paste", _enabled: Chartmaker.main.CanPaste()),
                new ContextMenuListSeparator(),
                new ContextMenuListAction("Rename", () => Rename(holder), KeyOf("ED:Rename"),
                    _enabled: Chartmaker.main.CanRename()),
                new ContextMenuListAction("Delete", () => KeyboardHandler.main.Keybindings["ED:Delete"].Invoke(), KeyOf("ED:Delete"), 
                    _enabled: Chartmaker.main.CanCopy()),
                new ContextMenuListSeparator(),
                new ContextMenuListAction("Expand Recursively", () => {ExpandRecursively(item); UpdateHolders(); },
                    _enabled: item.Children.Count > 0)
            };

            if (currentChart != null)
            {
                if (item.Target is LaneStyle laneStyle)
                {
                    int index = currentChart.Palette.LaneStyles.IndexOf(laneStyle);
                    rootItems.Add(new ContextMenuListSeparator());
                    rootItems.Add(new ContextMenuListAction("Move Up", () =>
                    {
                        int i = currentChart.Palette.LaneStyles.IndexOf(laneStyle);
                        if (i > 0)
                            Chartmaker.main.DoAction(new ChartmakerReorderListAction<LaneStyle>
                            {
                                Target = currentChart.Palette.LaneStyles, From = i, To = i - 1
                            });
                    }, _enabled: index > 0));
                    rootItems.Add(new ContextMenuListAction("Move Down", () =>
                    {
                        int i = currentChart.Palette.LaneStyles.IndexOf(laneStyle);
                        if (i >= 0 && i < currentChart.Palette.LaneStyles.Count - 1)
                            Chartmaker.main.DoAction(new ChartmakerReorderListAction<LaneStyle>
                            {
                                Target = currentChart.Palette.LaneStyles, From = i, To = i + 1
                            });
                    }, _enabled: index >= 0 && index < currentChart.Palette.LaneStyles.Count - 1));
                }
                else if (item.Target is HitStyle hitStyle)
                {
                    int index = currentChart.Palette.HitStyles.IndexOf(hitStyle);
                    rootItems.Add(new ContextMenuListSeparator());
                    rootItems.Add(new ContextMenuListAction("Move Up", () =>
                    {
                        int i = currentChart.Palette.HitStyles.IndexOf(hitStyle);
                        if (i > 0)
                            Chartmaker.main.DoAction(new ChartmakerReorderListAction<HitStyle>
                            {
                                Target = currentChart.Palette.HitStyles, From = i, To = i - 1
                            });
                    }, _enabled: index > 0));
                    rootItems.Add(new ContextMenuListAction("Move Down", () =>
                    {
                        int i = currentChart.Palette.HitStyles.IndexOf(hitStyle);
                        if (i >= 0 && i < currentChart.Palette.HitStyles.Count - 1)
                            Chartmaker.main.DoAction(new ChartmakerReorderListAction<HitStyle>
                            {
                                Target = currentChart.Palette.HitStyles, From = i, To = i + 1
                            });
                    }, _enabled: index >= 0 && index < currentChart.Palette.HitStyles.Count - 1));
                }
            }

            ContextMenuHolder.main.OpenRoot(new ContextMenuList(rootItems.ToArray()),
                (RectTransform)holder.transform, ContextMenuDirection.Cursor);

            ContextMenuListItem[] GetItems(object item, HierarchyItemType itemType)
            {
                Chart chart = Chartmaker.main.CurrentChart;
                PlayableSong song = Chartmaker.main.CurrentSong;
                switch (itemType)
                {
                    case HierarchyItemType.LaneStyle:
                    case HierarchyItemType.HitStyle:
                    case HierarchyItemType.Palette:
                        return new ContextMenuListItem[]
                        {
                            new ContextMenuListAction("Lane Style", () =>
                            {
                                LaneStyle target;

                                if (chart.Palette.LaneStyles.Count > 0)
                                    target = chart.Palette.LaneStyles[0];
                                else
                                    target = new LaneStyle()
                                    {
                                        LaneColor = song.InterfaceColor * new Color(1, 1, 1, .35f),
                                        JudgeColor = song.InterfaceColor,
                                    };

                                target = InspectorPanel.main.CurrentObject switch
                                {
                                    LaneStyle laneStyle => laneStyle,
                                    _ => target
                                };

                                Chartmaker.main.AddItem(target.DeepClone());
                            }),
                            
                            new ContextMenuListAction("Hit Style", () =>
                            {
                                HitStyle target;

                                if (chart.Palette.HitStyles.Count > 0)
                                    target = chart.Palette.HitStyles[0];
                                else
                                    target = new HitStyle()
                                    {
                                        NormalColor = song.InterfaceColor,
                                        CatchColor = Color.Lerp(song.InterfaceColor, song.BackgroundColor, .35f),
                                        HoldTailColor = song.InterfaceColor * new Color(1, 1, 1, .35f),
                                    };

                                target = InspectorPanel.main.CurrentObject switch
                                {
                                    HitStyle hitStyle => hitStyle,
                                    _ => target
                                };

                                Chartmaker.main.AddItem(target.DeepClone());
                            }),
                        };
                    
                    case HierarchyItemType.PlayableSong:
                    case HierarchyItemType.Cover:
                        return new ContextMenuListItem[]
                        {
                            new ContextMenuListAction("Cover Layer", () => ModalHolder.main.Spawn<NewCoverLayerModal>()),
                        };
                    
                    case HierarchyItemType.World:
                    case HierarchyItemType.Lane:
                    case HierarchyItemType.LaneGroup:
                        return new ContextMenuListItem[]
                        {
                            new ContextMenuListAction("Lane", () =>
                            {
                                (string group, ulong groupUuid) = InspectorPanel.main.CurrentObject switch
                                {
                                    Lane laneCurrentObject => (laneCurrentObject.Group, laneCurrentObject.GroupUuid),
                                    LaneGroup laneGroupCurrentObject => (laneGroupCurrentObject.Name, laneGroupCurrentObject.UUID),
                                    _ => ("", 0UL)
                                };

                                Lane lane = new Lane
                                {
                                    Position = new(0, -4, 0),
                                    Group = group,
                                    GroupUuid = groupUuid,
                                };

                                lane.LaneSteps.Add(new LaneStep
                                {
                                    StartPointPosition = new(-8, 0),
                                    EndPointPosition = new(8, 0),
                                    Offset = (BeatPosition)InformationBar.main.beat
                                });

                                lane.LaneSteps.Add(new LaneStep
                                {
                                    StartPointPosition = new(-8, 0),
                                    EndPointPosition = new(8, 0),
                                    Offset = (BeatPosition)(InformationBar.main.beat + 1),
                                });

                                Chartmaker.main.AddItem(lane);
                            }),
                            new ContextMenuListAction("Lane Group", () =>
                            {
                                (string parent, ulong parentUuid) = InspectorPanel.main.CurrentObject switch
                                {
                                    Lane laneCurrentObject => (laneCurrentObject.Group, laneCurrentObject.GroupUuid),
                                    LaneGroup laneGroupCurrentObject => (laneGroupCurrentObject.Group, laneGroupCurrentObject.GroupUuid),
                                    _ => ("", 0UL)
                                };

                                LaneGroup group = new LaneGroup {
                                    Group = parent,
                                    GroupUuid = parentUuid,
                                    Name = InspectorPanel.main.GetNewGroupName("Group 1"),
                                };
                                Chartmaker.main.AddItem(group);
                            }),
                        };
                    
                    default:
                        return new ContextMenuListItem[] {};
                }
            }
        }

        public void RenameCurrent() 
        {
            HierarchyItemHolder holder = Holders.Find(x => x.SelectedBackground.activeSelf);
            if (holder) holder.Rename();
        }

        public void Rename(HierarchyItemHolder holder) 
        {
            holder.Rename();
        }

        public void ExpandRecursively(HierarchyItem item) 
        {
            item.Expanded = true;
            foreach (HierarchyItem child in item.Children) if (child.Children.Count > 0) ExpandRecursively(child);
        }


        public void OnSearchFieldUpdate() 
        {
            UpdateHolders();
            bool active = !string.IsNullOrEmpty(SearchField.text);
            SearchButton.interactable = active;
            SearchIcon.gameObject.SetActive(!active);
            SearchClearIcon.gameObject.SetActive(active);
        }

        public void ClearSearch() 
        {
            SearchField.text = "";
        }

        // -------------------------------------------------- Resizing

        float HierarchyRestoreWidth = 0;

        public void ToggleExpand(HierarchyItem item) 
        {
            item.Expanded = !item.Expanded;
            UpdateHolders();
            if (TimelinePanel.main.LaneFilterMode == LaneFilterMode.HierarchyVisible) TimelinePanel.main.UpdateItems();
        }
    
        public void OnResizerDrag()
        {
            float scale = Chartmaker.main.ChartmakerCanvas.scaleFactor;
            ResizeHierarchy(Input.mousePosition.x / scale, false);
        }
        public void OnResizerEndDrag()
        {
            float scale = Chartmaker.main.ChartmakerCanvas.scaleFactor;
            ResizeHierarchy(Input.mousePosition.x / scale);
        }
    
        public void ResizeHierarchy(float width, bool snap = true)
        {
            const float MIN_FEASIBLE_WIDTH = 268;
            const float COLLAPSED_WIDTH = 69;
            const float TRANSITION_WIDTH = (MIN_FEASIBLE_WIDTH + COLLAPSED_WIDTH) / 2;

            float scale = Chartmaker.main.ChartmakerCanvas.scaleFactor;

            float maxWidth = Mathf.Max(MIN_FEASIBLE_WIDTH, Screen.width / scale * 0.33f);
            
            if (snap) width = 
                width < TRANSITION_WIDTH ? COLLAPSED_WIDTH : 
                width < MIN_FEASIBLE_WIDTH ? MIN_FEASIBLE_WIDTH :
                Mathf.Min(width, maxWidth);
            else width = Mathf.Clamp(Mathf.Floor(width), COLLAPSED_WIDTH, maxWidth);

            PanelHolder.anchoredPosition *= new Vector2Frag(x: Mathf.Min(MIN_FEASIBLE_WIDTH, width) - 226);
            PanelHolder.sizeDelta *= new Vector2Frag(x: Mathf.Max(width - 268 + 226, 226));
            Chartmaker.main.PlayerViewHolder.anchoredPosition = new(
                width, 
                Chartmaker.main.PlayerViewHolder.anchoredPosition.y
            );
            Chartmaker.main.PlayerViewHolder.sizeDelta = new(
                Chartmaker.main.InspectorHolder.anchoredPosition.x - Chartmaker.main.InspectorHolder.sizeDelta.x - width, 
                Chartmaker.main.PlayerViewHolder.sizeDelta.y
            );

            PlayerView.main.Update();
            PlayerView.main.UpdateObjects();

            if (snap)
            {
                IsCollapsed = width < TRANSITION_WIDTH;
                if (!IsCollapsed) HierarchyRestoreWidth = width;
                HierarchyTabButton.interactable = IsCollapsed;
                CollapserButton.gameObject.SetActive(!IsCollapsed);
            }
        }
    
        public void Collapse()
        {
            HierarchyRestoreWidth = PanelHolder.sizeDelta.x;
            ResizeHierarchy(0, true);
        }
    
        public void Restore()
        {
            ResizeHierarchy(HierarchyRestoreWidth, true);
        }

        // -------------------------------------------------- Dragging

        bool isDragging = false;

        bool                isDragInto;
        HierarchyItemHolder item1 = null, item2 = null;

        bool CanDrag(HierarchyItemHolder item) 
        {
            return item.Target.Type is HierarchyItemType.CoverLayer or HierarchyItemType.LaneGroup or HierarchyItemType.Lane;
        }

        bool CanDragInto(HierarchyItemHolder item, HierarchyItemHolder target) 
        {
            return item != target 
                   && (target.Target.Type is HierarchyItemType.LaneGroup && item.Target.Type is HierarchyItemType.Lane or HierarchyItemType.LaneGroup);
        }

        bool CanDragBetween(HierarchyItemHolder item, HierarchyItemHolder before, HierarchyItemHolder after) 
        {
            return (item.Target.Type is HierarchyItemType.Lane && (before.Target.Type is HierarchyItemType.World or HierarchyItemType.Lane || after.Target.Type is HierarchyItemType.Lane))
                   || (item.Target.Type is HierarchyItemType.LaneGroup && (before.Target.Type is HierarchyItemType.World or HierarchyItemType.LaneGroup));
        }

        bool IsLaneGroupDraggingIntoSelf(LaneGroup dragging, ulong targetUuid)
        {
            List<LaneGroup> groups = Chartmaker.main.CurrentChart.Groups;
            LaneGroup current = targetUuid != 0 ? groups.Find(g => g.UUID == targetUuid) : null;

            int guard = groups.Count + 1;
            while (current != null && guard-- > 0)
            {
                if (current.UUID == dragging.UUID) return true;

                current = current.GroupUuid != 0
                    ? groups.Find(g => g.UUID == current.GroupUuid)
                    : null;
            }

            return guard <= 0;
        }

        IChartmakerAction GetDragAction(HierarchyItemHolder item)
        {
            // Cleared when a drag starts and only set once the pointer is over a valid drop
            // target, so releasing anywhere else leaves it null. Every branch below reads it.
            if (item1 == null) return null;

            if (isDragInto)
            {
                if (item.Target.Target is Lane lane)
                {
                    List<Lane> list = Chartmaker.main.CurrentChart.Lanes;
                    int index = list.IndexOf(lane);

                    ChartmakerArrangeLaneAction rearrangeLaneAction(Lane adjacent, string group, ulong groupUuid) => new () {
                        Target = lane,
                        BeforeAdjacent = index > 0 ? list[index - 1] : null,
                        BeforeAdjacentUuid = index > 0 ? list[index - 1].UUID : 0,
                        BeforeGroup = lane.Group,
                        BeforeGroupUuid = lane.GroupUuid,
                        AfterAdjacent = adjacent,
                        AfterAdjacentUuid = adjacent?.UUID ?? 0,
                        AfterGroup = group,
                        AfterGroupUuid = groupUuid
                    };

                    if (item1.Target.Target is LaneGroup group1)
                    {
                        return rearrangeLaneAction(list[^1], group1.Name, group1.UUID);
                    }
                }
                else if (item.Target.Target is LaneGroup group) 
                {
                    List<LaneGroup> list = Chartmaker.main.CurrentChart.Groups;
                    int index = list.IndexOf(group);

                    ChartmakerArrangeLaneGroupAction rearrangeGroupAction(LaneGroup adjacent, string parent, ulong parentUuid) => new () {
                        Target = group,
                        BeforeAdjacent = index > 0 ? list[index - 1] : null,
                        BeforeAdjacentUuid = index > 0 ? list[index - 1].UUID : 0,
                        BeforeGroup = group.Group,
                        BeforeGroupUuid = group.GroupUuid,
                        AfterAdjacent = adjacent,
                        AfterAdjacentUuid = adjacent?.UUID ?? 0,
                        AfterGroup = parent,
                        AfterGroupUuid = parentUuid
                    };


                    if (item1.Target.Target is LaneGroup group1)
                    {
                        if (IsLaneGroupDraggingIntoSelf(group, group1.UUID)) return null;
                        return rearrangeGroupAction(list[^1], group1.Name, group1.UUID);
                    }
                }
            }
            else
            {
                if (item1 == item || item2 == item) return null;

                if (item.Target.Target is Lane lane)
                {
                    List<Lane> list = Chartmaker.main.CurrentChart.Lanes;
                    int index = list.IndexOf(lane);

                    ChartmakerArrangeLaneAction rearrangeLaneAction(Lane adjacent, string group, ulong groupUuid) => new () {
                        Target = lane,
                        BeforeAdjacent = index > 0 ? list[index - 1] : null,
                        BeforeAdjacentUuid = index > 0 ? list[index - 1].UUID : 0,
                        BeforeGroup = lane.Group,
                        BeforeGroupUuid = lane.GroupUuid,
                        AfterAdjacent = adjacent,
                        AfterAdjacentUuid = adjacent?.UUID ?? 0,
                        AfterGroup = group,
                        AfterGroupUuid = groupUuid
                    };

                    if (item1.Target.Type == HierarchyItemType.World)
                    {
                        return rearrangeLaneAction(list[^1], "", 0);
                    }
                    if (item1.Target.Target is Lane lane1)
                    {
                        return rearrangeLaneAction(lane1, lane1.Group, lane1.GroupUuid);
                    }
                    if (item1.Target.Target is LaneGroup group1)
                    {
                        if (item1.Target.Children.Count > 0 && item1.Target.Expanded)
                            return rearrangeLaneAction(null, group1.Name, group1.UUID);
                        else 
                            return rearrangeLaneAction(null, group1.Group, group1.GroupUuid);
                    }
                }
                else if (item.Target.Target is LaneGroup group) 
                {
                    List<LaneGroup> list = Chartmaker.main.CurrentChart.Groups;
                    int index = list.IndexOf(group);

                    ChartmakerArrangeLaneGroupAction rearrangeGroupAction(LaneGroup adjacent, string parent, ulong parentUuid) => 
                        IsLaneGroupDraggingIntoSelf(group, parentUuid) ? null : new () {
                            Target = group,
                            BeforeAdjacent = index > 0 ? list[index - 1] : null,
                            BeforeAdjacentUuid = index > 0 ? list[index - 1].UUID : 0,
                            BeforeGroup = group.Group,
                            BeforeGroupUuid = group.GroupUuid,
                            AfterAdjacent = adjacent,
                            AfterAdjacentUuid = adjacent?.UUID ?? 0,
                            AfterGroup = parent,
                            AfterGroupUuid = parentUuid
                        };


                    if (item1.Target.Type == HierarchyItemType.World)
                    {
                        return rearrangeGroupAction(list[^1], "", 0);
                    }
                    if (item1.Target.Target is LaneGroup group1)
                    {
                        if (item1.Target.Children.Count > 0 && item1.Target.Expanded)
                            return rearrangeGroupAction(null, group1.Name, group1.UUID);
                        else 
                            return rearrangeGroupAction(group1, group1.Group, group1.GroupUuid);
                    }
                }
            }

            return null;
        }

        public void OnItemBeginDrag(HierarchyItemHolder item, PointerEventData eventData)
        {
            foreach (var i in Holders) i.SelectedBackground.SetActive(i == item);
            HolderGroup.blocksRaycasts = false;
            isDragging = true;
        }

        public void OnItemDrag(HierarchyItemHolder item, PointerEventData eventData)
        {
            if (CanDrag(item))
            {
                DragIntoIndicator.gameObject.SetActive(false);
                DragBetweenIndicator.gameObject.SetActive(false);
                item1 = null; item2 = null;

                float itemHeight = ((RectTransform)Holders[0].transform).rect.height;
                RectOffset padding = HolderLayoutGroup.padding;
                Vector3[] corners = new Vector3[4];
                HolderParent.GetWorldCorners(corners);
                float pos = (corners[2].y - eventData.position.y - padding.top) / itemHeight;
                pos = Mathf.Clamp(pos, 0, Holders.Count) - 0.5f;

                int intPos = Mathf.RoundToInt(pos);
                float snapDist = Math.Abs(pos - Mathf.Round(pos));
                var intItem = intPos > Holders.Count - 1 ? null : Holders[intPos];
                bool canDragInto = intItem && CanDragInto(item, intItem);

                float snapDistThres = 0.25f;
            
                dragInto:
                if (snapDist < snapDistThres && canDragInto) 
                {
                    isDragInto = true; 
                    item1 = intItem; 
                    item2 = null;
                
                    DragIntoIndicator.gameObject.SetActive(true);
                    DragIntoIndicator.anchoredPosition = new Vector2(
                        intItem.IndentBox.minWidth + padding.left - 24,
                        -intPos * itemHeight - padding.top
                    );
                
                    UpdateCursor(CursorStyle.HandGrabbing);
                }
                else 
                {
                    int beforePos = Mathf.RoundToInt(pos - 0.5f);
                    HierarchyItemHolder before = beforePos < 0 
                        ? null : Holders[beforePos];
                
                    var afterPos = Mathf.RoundToInt(pos + 0.5f);
                    HierarchyItemHolder after = afterPos > Holders.Count - 1 
                        ? null : Holders[afterPos];

                    if (CanDragBetween(item, before, after)) 
                    {
                        isDragInto = false;
                        item1 = before; 
                        item2 = after;
                    
                        DragBetweenIndicator.gameObject.SetActive(true);
                        DragBetweenIndicator.anchoredPosition = new Vector2(
                            Math.Max(after ? after.IndentBox.minWidth : 0, before ? before.IndentBox.minWidth : 0) + padding.left - 24,
                            -Mathf.Round(pos + 0.5f) * itemHeight - padding.top
                        );
                    
                        UpdateCursor(CursorStyle.HandGrabReady);
                    }
                    else if (canDragInto)
                    {
                        snapDistThres = 1;
                    
                        // gaming
                        goto dragInto;
                    }
                    else
                        UpdateCursor(CursorStyle.HandGrabbingBlocked);
                }
            }
            else 
                UpdateCursor(CursorStyle.HandGrabbingBlocked);
        }

        public void OnItemEndDrag(HierarchyItemHolder item, PointerEventData eventData)
        {
            // The cleanup restores blocksRaycasts, so anything thrown above it leaves the panel
            // unable to receive input at all — with isDragging stuck true, no drag can start to
            // clear it either.
            try
            {
                IChartmakerAction action = GetDragAction(item);

                if (action != null)
                    Chartmaker.main.DoAction(action);
            }
            finally
            {
                UpdateHolders();
                UpdateCursor(0);

                isDragging = false;

                DragIntoIndicator.gameObject.SetActive(false);
                DragBetweenIndicator.gameObject.SetActive(false);

                HolderGroup.blocksRaycasts = true;
            }
        }

        CursorStyle CurrentCursor = CursorStyle.None;

        public void UpdateCursor(CursorStyle cursor)
        {
            if (CurrentCursor != cursor)
            {
                if (CurrentCursor != 0)
                    CursorManager.main.PopCursor();
            
                if (cursor != 0) 
                    CursorManager.main.PushCursor(cursor);
            
                CurrentCursor = cursor;
            }
        }
    }

    public enum HierarchyMode 
    {
        PlayableSong,
        Chart,
    }

    public class HierarchyItem
    {
        public string              Name;
        public string              Subname;
        public HierarchyItemType   Type;
        public object              Target;
        public List<HierarchyItem> Children = new();
    
        public bool Expanded;
    }

    public enum HierarchyContext 
    {
        Hierarchy,
        SearchResult
    }

    public enum HierarchyItemType 
    {
        Chart        = 0,
        Camera       = 1,
        Palette      = 2,
        LaneStyle    = 3,
        HitStyle     = 4,
        World        = 5,
        LaneGroup    = 6,
        Lane         = 7,
        PlayableSong = 8,
        Cover        = 9,
        CoverLayer   = 10,
    }
}