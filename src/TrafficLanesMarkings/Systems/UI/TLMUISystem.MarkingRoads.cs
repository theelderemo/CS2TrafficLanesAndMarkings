using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine.InputSystem;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // The marking panel for a selected road: the game's lines along it, each left as the game
    // paints it, hidden or in another style, and the whole-road switch. Shift applies a choice
    // along the stretch between the two nearest junctions.
    public partial class TLMUISystem
    {
        // Choices the panel sends for a road line besides a MarkingStyle value.
        private const int kRoadLineGame = -1;
        private const int kRoadLineHidden = -2;

        // The selected road's lines, refreshed every frame the road is selected; rows of the
        // panel, its commands and the overlay all index this list.
        private readonly List<MarkingRoadLine> _roadRows = new List<MarkingRoadLine>();
        private readonly List<float> _roadBoundaryScratch = new List<float>();
        private Entity _roadRowsEdge;

        private int _uiHoveredRoadLine = -1;

        /// <summary>Lateral position of the road line row hovered in the panel, for the overlay.</summary>
        public bool TryGetHoveredRoadLine(out Entity edge, out float lateralM)
        {
            edge = _roadRowsEdge;
            lateralM = 0f;
            if (edge == Entity.Null || _uiHoveredRoadLine < 0 || _uiHoveredRoadLine >= _roadRows.Count) return false;
            lateralM = _roadRows[_uiHoveredRoadLine].lateralM;
            return true;
        }

        private void CreateMarkingRoadBindings()
        {
            CreateTrigger<int, int>("SetRoadLine", OnSetRoadLine);
            CreateTrigger<int>("SetHoveredRoadLine", OnSetHoveredRoadLine);
        }

        private void RefreshRoadRows(Entity edge)
        {
            if (edge != _roadRowsEdge)
            {
                _roadRowsEdge = edge;
                _uiHoveredRoadLine = -1;
            }
            if (edge == Entity.Null || !EntityManager.Exists(edge))
            {
                _roadRows.Clear();
                return;
            }
            MarkingEdgeLineExtractor.CollectRows(EntityManager, edge, _roadRows, _roadBoundaryScratch);
        }

        private int RoadChoice(Entity edge, MarkingRoadLine row)
        {
            if (row.saved < 0 || !EntityManager.HasBuffer<MarkingEdgeLine>(edge)) return kRoadLineGame;
            var lines = EntityManager.GetBuffer<MarkingEdgeLine>(edge, isReadOnly: true);
            if (row.saved >= lines.Length) return kRoadLineGame;
            var entry = lines[row.saved];
            return entry.mode switch
            {
                MarkingEdgeLineMode.Hidden => kRoadLineHidden,
                MarkingEdgeLineMode.Restyled => entry.style,
                _ => kRoadLineGame,
            };
        }

        private void HashRoad(ref Fnv1a h, Entity edge)
        {
            h.Add(edge != Entity.Null ? edge.Index : -1);
            if (edge == Entity.Null) return;
            h.Add(MarkingEdgeLines.IsHiddenWhole(EntityManager, edge));
            h.Add(MarkingEdgeLines.HasAny(EntityManager, edge));
            h.Add(_roadRows.Count);
            for (int i = 0; i < _roadRows.Count; i++)
            {
                h.Add(_roadRows[i].lateralM);
                h.Add(_roadRows[i].painted);
                h.Add(RoadChoice(edge, _roadRows[i]));
            }
            h.Add(_tool.StretchApplied);
            h.Add(_tool.StretchSkipped);
            h.Add(_tool.StretchTick);
        }

        private void FillRoad(PanelStateVM vm, Entity edge)
        {
            vm.selectedEdgeIndex = edge != Entity.Null ? edge.Index : -1;
            if (edge == Entity.Null) return;
            vm.vanillaHidden = MarkingEdgeLines.IsHiddenWhole(EntityManager, edge);
            vm.roadHasSettings = MarkingEdgeLines.HasAny(EntityManager, edge);
            vm.roadLines = new RoadLineVM[_roadRows.Count];
            for (int i = 0; i < _roadRows.Count; i++)
            {
                vm.roadLines[i] = new RoadLineVM
                {
                    rowIndex = i,
                    choice = RoadChoice(edge, _roadRows[i]),
                    painted = _roadRows[i].painted,
                };
            }
            vm.stretchApplied = _tool.StretchApplied;
            vm.stretchSkipped = _tool.StretchSkipped;
            vm.stretchTick = _tool.StretchTick;
        }

        private static bool ShiftHeld => Keyboard.current != null && Keyboard.current.shiftKey.isPressed;

        /// <summary>One road line: <paramref name="choice"/> is -1 (the game's own), -2 (hidden)
        /// or a MarkingStyle value. With Shift, the same line along the stretch.</summary>
        private void OnSetRoadLine(int rowIndex, int choice)
        {
            Entity edge = _tool.SelectedEdge;
            if (edge == Entity.Null || rowIndex < 0 || rowIndex >= _roadRows.Count)
            {
                log.Warn($"SetRoadLine ignored — no road selected or row {rowIndex} out of range");
                return;
            }
            float lateral = _roadRows[rowIndex].lateralM;
            MarkingEdgeLineMode? mode = choice == kRoadLineHidden ? MarkingEdgeLineMode.Hidden
                : choice >= 0 ? MarkingEdgeLineMode.Restyled
                : (MarkingEdgeLineMode?)null;
            int style = Math.Max(choice, 0);

            if (ShiftHeld)
            {
                ApplyAlongStretch(edge, (target, sameWay) =>
                {
                    float x = sameWay ? lateral : -lateral;
                    if (!MarkingEdgeLines.HasBoundary(EntityManager, target, x)) return false;
                    MarkingEdgeLines.Set(EntityManager, target, x, mode, style);
                    return true;
                });
            }
            else
            {
                MarkingEdgeLines.Set(EntityManager, edge, lateral, mode, style);
            }
            log.Debug($"UI: road #{edge.Index} line at {lateral:0.00} m → {(mode == null ? "game" : mode == MarkingEdgeLineMode.Hidden ? "hidden" : ((MarkingStyle)style).ToString())}{(ShiftHeld ? " along the stretch" : "")}");
        }

        /// <summary>The whole-road switch, the road's counterpart of the junction's "vanilla
        /// markings". With Shift, the stretch takes the selected road's new state.</summary>
        private void ToggleRoadVanillaMarkings(Entity edge)
        {
            bool hide = !MarkingEdgeLines.IsHiddenWhole(EntityManager, edge);
            if (ShiftHeld)
                ApplyAlongStretch(edge, (target, sameWay) => { MarkingEdgeLines.SetHiddenWhole(EntityManager, target, hide); return true; });
            else
                MarkingEdgeLines.SetHiddenWhole(EntityManager, edge, hide);
            log.Debug($"UI: vanilla markings on road #{edge.Index} → {(hide ? "hidden" : "shown")}{(ShiftHeld ? " along the stretch" : "")}");
        }

        /// <summary>Runs <paramref name="apply"/> on the selected road and on every road of its
        /// stretch whose lanes match (MarkingEdgeLines.ForEachInStretch); the counts go to the
        /// panel, the selected road included in the changed ones.</summary>
        private void ApplyAlongStretch(Entity edge, Func<Entity, bool, bool> apply)
        {
            bool self = apply(edge, true);
            MarkingEdgeLines.ForEachInStretch(EntityManager, edge, apply, out int applied, out int skipped);
            _tool.ReportStretch(applied + (self ? 1 : 0), skipped);
            log.Debug($"UI: road #{edge.Index} along the stretch: {applied} other road(s) changed, {skipped} skipped");
        }

        private void OnSetHoveredRoadLine(int rowIndex)
        {
            _uiHoveredRoadLine = rowIndex;
        }
    }
}
