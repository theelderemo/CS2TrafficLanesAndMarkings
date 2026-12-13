using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Prefabs;
using Edge = Game.Net.Edge;

namespace TrafficLanesMarkings.Systems.Emission;

// The TLM checks of the secondary lane pass, kept out of the vanilla copy so its diff stays a few
// marked lines (see the header of CustomSecondaryLaneSystem.cs).
public partial class CustomSecondaryLaneSystem
{
	/// <summary>The parallel parking clones, and whether banned sides lose them (the automatic
	/// layer is on and Parking Restrictions is switched on for the city), handed to the job each
	/// frame. Prefab entities are looked up on every update because the clone
	/// systems' UpdatePrefab recreates them.</summary>
	public struct TlmParkingPrefabs
	{
		public Entity lineEU;
		public Entity lineNA;
		public Entity endEU;
		public Entity endNA;
		public bool enabled;

		public static TlmParkingPrefabs Get(ParkingLineCloneSystem clones)
		{
			var result = new TlmParkingPrefabs { enabled = AutoMarkingSystem.ParkingLinesFollowBans };
			if (clones != null) clones.GetCloneEntities(out result.lineEU, out result.lineNA, out result.endEU, out result.endNA);
			return result;
		}

		public bool Contains(Entity prefab)
			=> prefab != Entity.Null && (prefab == lineEU || prefab == lineNA || prefab == endEU || prefab == endNA);
	}

	/// <summary>The line style clones for the city's theme, indexed by MarkingStyle value, handed
	/// to the job each frame for restyled lines along roads. Entities are looked up every update
	/// for the same reason as <see cref="TlmParkingPrefabs"/>.</summary>
	public struct TlmLineStyles
	{
		public FixedList512Bytes<Entity> prefabs;

		public Entity Get(int style) => style >= 0 && style < prefabs.Length ? prefabs[style] : Entity.Null;
	}

	private static readonly int s_TlmStyleCount = System.Enum.GetValues(typeof(MarkingStyle)).Length;
	private EdgeLineCloneSystem m_TlmEdgeLineCloneSystem;
	private PrefabSystem m_TlmPrefabSystem;

	private TlmLineStyles TlmGetLineStyles()
	{
		var result = new TlmLineStyles();
		m_TlmEdgeLineCloneSystem ??= World.GetOrCreateSystemManaged<EdgeLineCloneSystem>();
		m_TlmPrefabSystem ??= World.GetOrCreateSystemManaged<PrefabSystem>();
		bool isNA = MarkingSublanes.IsNATheme(m_TlmPrefabSystem, m_CityConfigurationSystem);
		for (int i = 0; i < s_TlmStyleCount && result.prefabs.Length < result.prefabs.Capacity; i++)
			result.prefabs.Add(m_TlmEdgeLineCloneSystem.GetCloneEntity((MarkingStyle)i, isNA));
		return result;
	}

	private partial struct UpdateLanesJob
	{
		/// <summary>The player's setting (MarkingEdgeLine) for the road line a marking of
		/// <paramref name="owner"/> is about to be painted along, the boundary of the two lane
		/// corners. True: leave the marking out (hidden, or the restyled line was already painted
		/// at this corner). A restyled line gets <paramref name="prefab"/> swapped for its style's
		/// clone. An edge without settings returns false at the first test.</summary>
		private bool TlmEdgeLine(Entity owner, Entity lane, bool inverted, Entity otherLane, bool otherInverted, ref Entity prefab, ref bool restyledHere)
		{
			if (!m_TlmEdgeLines.TryGetBuffer(owner, out var lines) || lines.Length == 0) return false;
			bool haveA = TlmBoundary(owner, lane, inverted, out float a);
			bool haveB = TlmBoundary(owner, otherLane, otherInverted, out float b);
			for (int i = 0; i < lines.Length; i++)
			{
				var line = lines[i];
				if (!(haveA && math.abs(line.lateralM - a) < MarkingEdgeLine.kMatchM) && !(haveB && math.abs(line.lateralM - b) < MarkingEdgeLine.kMatchM)) continue;
				switch (line.mode)
				{
					case MarkingEdgeLineMode.Hidden:
						return true;
					case MarkingEdgeLineMode.Restyled:
						if (restyledHere) return true;
						Entity clone = m_TlmLineStyles.Get(line.style);
						if (!TlmUsable(clone)) clone = m_TlmLineStyles.Get((int)MarkingStyle.Solid);
						if (!TlmUsable(clone)) return false;
						prefab = clone;
						restyledHere = true;
						return false;
					default:
						return false;
				}
			}
			return false;
		}

		private bool TlmUsable(Entity prefab)
			=> prefab != Entity.Null && m_PrefabSecondaryLaneData.HasComponent(prefab) && m_PrefabLaneArchetypeData.HasComponent(prefab);

		/// <summary>Lateral position in the edge's composition of one side of an edge lane:
		/// metres from the centre, positive to the edge's right. A corner that is not inverted
		/// is the lane's right side in its own direction (UpdateLanes adds it with
		/// MathUtils.Right); a lane flagged Invert in the composition runs against the edge
		/// (LaneSystem.CreateEdgeLane inverts it), so its right side is the edge's left.</summary>
		private bool TlmBoundary(Entity edge, Entity lane, bool inverted, out float lateralM)
		{
			lateralM = 0f;
			if (lane == Entity.Null || !m_LaneData.TryGetComponent(lane, out var laneData)) return false;
			if (!m_TlmCompositionData.TryGetComponent(edge, out var composition) || !m_TlmCompositionLanes.TryGetBuffer(composition.m_Edge, out var compositionLanes)) return false;
			int index = laneData.m_MiddleNode.GetLaneIndex() & 0xFF;
			for (int i = 0; i < compositionLanes.Length; i++)
			{
				var entry = compositionLanes[i];
				if (entry.m_Index != index || (entry.m_Flags & (LaneFlags.Master | LaneFlags.Secondary)) != 0) continue;
				if (!m_PrefabLaneData.TryGetComponent(entry.m_Lane, out var laneDataPrefab)) return false;
				float half = laneDataPrefab.m_Width * 0.5f;
				bool edgeRight = inverted == ((entry.m_Flags & LaneFlags.Invert) != 0);
				lateralM = entry.m_Position.x + (edgeRight ? half : -half);
				return true;
			}
			return false;
		}

		/// <summary>True when <paramref name="marking"/> is one of the parallel parking clones and
		/// <paramref name="lane"/> is a parking lane of the owner on a side where the player banned
		/// parking (ParkingBan, the same side test as ParkingBanSystem.SideOf).</summary>
		private bool TlmSkipParking(Entity owner, Entity lane, Entity marking)
		{
			if (!m_TlmParkingPrefabs.enabled || lane == Entity.Null || !m_TlmParkingPrefabs.Contains(marking)) return false;
			if (!m_ParkingBans.TryGetComponent(owner, out var ban) || ban.sides == RoadSides.None) return false;
			if (!m_ParkingLaneData.TryGetComponent(lane, out var parking)) return false;
			RoadSides side = (parking.m_Flags & ParkingLaneFlags.RightSide) != 0 ? RoadSides.Right : RoadSides.Left;
			return (ban.sides & side) != 0;
		}

		/// <summary>True when <paramref name="lane"/> is a crosswalk of the node and the road it
		/// crosses is set to hide its crosswalk paint. A crosswalk can be split into pieces at
		/// medians, so it is matched to a road by where it is: the road whose node-side cap is
		/// nearest to the piece's middle.</summary>
		private bool TlmHideCrosswalk(Entity node, Entity lane)
		{
			if (!m_MarkingApproaches.TryGetBuffer(node, out var approaches) || approaches.Length == 0) return false;
			if (!m_PedestrianLaneData.TryGetComponent(lane, out var pedestrian) || (pedestrian.m_Flags & PedestrianLaneFlags.Crosswalk) == 0) return false;
			if (!m_ConnectedEdges.TryGetBuffer(node, out var connected)) return false;
			float2 middle = MathUtils.Position(m_CurveData[lane].m_Bezier, 0.5f).xz;

			Entity nearest = Entity.Null;
			float best = float.MaxValue;
			for (int i = 0; i < connected.Length; i++)
			{
				Entity edge = connected[i].m_Edge;
				if (!m_EdgeData.TryGetComponent(edge, out Edge ends) || !m_EdgeGeometryData.TryGetComponent(edge, out var geometry)) continue;
				Line2.Segment cap;
				if (ends.m_Start == node) cap = new Line2.Segment(geometry.m_Start.m_Left.a.xz, geometry.m_Start.m_Right.a.xz);
				else if (ends.m_End == node) cap = new Line2.Segment(geometry.m_End.m_Left.d.xz, geometry.m_End.m_Right.d.xz);
				else continue;
				float distance = MathUtils.Distance(cap, middle, out _);
				if (distance < best) { best = distance; nearest = edge; }
			}
			if (nearest == Entity.Null) return false;
			for (int i = 0; i < approaches.Length; i++)
				if (approaches[i].edge == nearest) return (approaches[i].flags & MarkingApproachFlags.HideCrosswalkPaint) != 0;
			return false;
		}
	}
}
