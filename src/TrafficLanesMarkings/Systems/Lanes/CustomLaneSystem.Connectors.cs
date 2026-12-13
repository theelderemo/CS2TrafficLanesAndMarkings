using System.Collections.Generic;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Utilities;

// TLM's part of the lane system: applying the player's lane connectors (Components/LaneConnector)
// while a junction's car lanes are built. Everything here is hand-written; the other half of
// this partial class (CustomLaneSystem.cs) is generated from the game's LaneSystem by
// tools/port-lanesystem.ps1, which also inserts the few calls into this file ("TLM:" there).
//
// How the game builds a junction's car lanes: for each incoming carriageway (a "source group")
// ProcessCarConnectPositions decides which of its lanes connects to which outgoing lane and
// calls CreateNodeLane once per connection; a loop after it creates one path-finding lane
// ("master lane") per source group / target group pair.
//
// What TLM changes, only for a source group in which at least one lane has connectors:
//   1. TlmBeginGroup switches recording on. While it is on, CreateNodeLane (the wrapper below)
//      records what the game asks for and creates nothing.
//   2. TlmEndGroup drops the recorded connections of lanes that have connectors, adds the
//      player's connections for those lanes, orders the result left to right and creates it
//      through the game's own code (CreateNodeLaneVanilla), so the lanes get the same prefabs,
//      curves, flags and signals a game-made connection would.
//   3. A target carriageway that ends up with no connection from this group must not get a
//      master lane, or path-finding would still route through it: TlmGroupBlocked.
// Lanes without connectors in such a group keep exactly the connections the game chose.
// Groups without connectors or arrows, and everything that is not a road junction's car lanes,
// never enter this code.
//
// Lane arrows (Components/LaneArrow) go through the same recording: TlmApplyArrows rebuilds the
// connections to a target carriageway only when the arrows change which lanes lead there, and
// leaves every other carriageway's connections as the game recorded them.
//
// Feature switches (m_TlmCity, the city's CitySettings): the connectors, junction rules and
// priority signs of a switched-off feature are read as if the junction had none.
//
// Policies (the same m_TlmCity) stand in where the player has set nothing, and write nothing:
// dedicated turning lanes give an approach without arrows or connectors the arrows of the
// first layout (TlmTurningLanes); the U-turn and lane-change policies give an approach
// without that rule the policy's (TlmLaneRules); priority signs count at traffic lights
// (TlmYield). Each is behind its policy value, so a city with none set takes no new path.
namespace TrafficLanesMarkings.Systems.Lanes
{

public partial class CustomLaneSystem
{
	private BufferLookup<LaneConnector> m_TlmConnectorLookup;

	private bool m_TlmConnectorLookupCreated;

	/// <summary>Read access to the connector buffers for this update's job.</summary>
	private BufferLookup<LaneConnector> TlmConnectorLookup()
	{
		if (!m_TlmConnectorLookupCreated)
		{
			m_TlmConnectorLookup = GetBufferLookup<LaneConnector>(isReadOnly: true);
			m_TlmConnectorLookupCreated = true;
		}
		m_TlmConnectorLookup.Update(this);
		return m_TlmConnectorLookup;
	}

	private BufferLookup<LaneArrow> m_TlmArrowLookup;

	private bool m_TlmArrowLookupCreated;

	private BufferLookup<LaneArrow> TlmArrowLookup()
	{
		if (!m_TlmArrowLookupCreated)
		{
			m_TlmArrowLookup = GetBufferLookup<LaneArrow>(isReadOnly: true);
			m_TlmArrowLookupCreated = true;
		}
		m_TlmArrowLookup.Update(this);
		return m_TlmArrowLookup;
	}

	private BufferLookup<JunctionRule> m_TlmRuleLookup;

	private bool m_TlmRuleLookupCreated;

	private BufferLookup<JunctionRule> TlmRuleLookup()
	{
		if (!m_TlmRuleLookupCreated)
		{
			m_TlmRuleLookup = GetBufferLookup<JunctionRule>(isReadOnly: true);
			m_TlmRuleLookupCreated = true;
		}
		m_TlmRuleLookup.Update(this);
		return m_TlmRuleLookup;
	}

	private BufferLookup<PrioritySign> m_TlmSignLookup;

	private bool m_TlmSignLookupCreated;

	private BufferLookup<PrioritySign> TlmSignLookup()
	{
		if (!m_TlmSignLookupCreated)
		{
			m_TlmSignLookup = GetBufferLookup<PrioritySign>(isReadOnly: true);
			m_TlmSignLookupCreated = true;
		}
		m_TlmSignLookup.Update(this);
		return m_TlmSignLookup;
	}

	/// <summary>One CreateNodeLane call, held back until the whole source group is known.</summary>
	private struct TlmPendingLane
	{
		public ConnectPosition m_Source;

		public ConnectPosition m_Target;

		public CompositionFlags m_IntersectionFlags;

		public RoadTypes m_RoadPassThrough;

		public uint m_Group;

		public int m_Yield;

		public int m_SourceIndex;

		public int m_TargetIndex;

		public bool m_IsUnsafe;

		public bool m_IsForbidden;

		public bool m_IsTurn;

		public bool m_IsRight;

		public bool m_IsGentle;

		public bool m_IsUTurn;

		public bool m_IsLeftLimit;

		public bool m_IsRightLimit;

		public bool m_IsMergeLeft;

		public bool m_IsMergeRight;

		// A connection the player drew, as opposed to one the game asked for.
		public bool m_IsCustom;

		// Whether the game counts this connection when it decides the master lane's flags. It
		// counts the regular lane-to-lane connections and not the extra ones it adds at the
		// edges of a group, which it creates with lane index 0 or 16383.
		public bool m_Counts;
	}

	/// <summary>Target carriageway first, then left to right by source lane and target lane:
	/// the order in which the game numbers the lanes of one group.</summary>
	private struct TlmPendingComparer : IComparer<TlmPendingLane>
	{
		public int Compare(TlmPendingLane x, TlmPendingLane y)
		{
			if (x.m_Group != y.m_Group)
			{
				return x.m_Group < y.m_Group ? -1 : 1;
			}
			if (x.m_SourceIndex != y.m_SourceIndex)
			{
				return x.m_SourceIndex - y.m_SourceIndex;
			}
			return x.m_TargetIndex - y.m_TargetIndex;
		}
	}

	/// <summary>State of the connector pass for the source group being built. It lives in
	/// the job's LaneBuffer, which is created per chunk, so each worker thread has its own.</summary>
	private struct TlmGroupState
	{
		public NativeList<TlmPendingLane> m_Pending;

		// m_GroupIndex of every target carriageway the current source group must not reach.
		public NativeList<ushort> m_BlockedGroups;

		// One element: non-zero while CreateNodeLane records instead of creating.
		public NativeArray<int> m_Recording;

		public TlmGroupState(Allocator allocator)
		{
			m_Pending = new NativeList<TlmPendingLane>(16, allocator);
			m_BlockedGroups = new NativeList<ushort>(8, allocator);
			m_Recording = new NativeArray<int>(1, allocator);
		}

		public void Dispose()
		{
			m_Pending.Dispose();
			m_BlockedGroups.Dispose();
			m_Recording.Dispose();
		}
	}

	// m_TlmConnectors, m_TlmArrows, m_TlmRules, m_TlmSigns and m_TlmCity are declared in the
	// generated half (port script, 5f).
	private partial struct UpdateLanesJob
	{
		/// <summary>Priority signs (Components/PrioritySign). Called with the yield value the
		/// game worked out for one source group; returns the player's instead when the group's
		/// road has a sign. The values are CreateNodeLane's: -1 right of way, 1 yield, 2 stop.
		/// Signals win: with traffic lights or a level crossing the game's value stands, as it
		/// does in CalculateYieldOffset.</summary>
		private int TlmYield(Entity owner, ConnectPosition source, int yield, CompositionFlags intersectionFlags, bool isTemp)
		{
			if (isTemp || !m_TlmCity.IsOn(Feature.PrioritySigns) || (intersectionFlags.m_General & CompositionFlags.General.LevelCrossing) != 0)
			{
				return yield;
			}
			// With lights the signs only decide between movements that have green together,
			// and only when the policy asks for it.
			if ((intersectionFlags.m_General & CompositionFlags.General.TrafficLights) != 0 && !m_TlmCity.IsSet(PolicyId.PrioritySignsAtLights))
			{
				return yield;
			}
			if (!m_TlmSigns.TryGetBuffer(owner, out var bufferData))
			{
				return yield;
			}
			for (int i = 0; i < bufferData.Length; i++)
			{
				PrioritySign prioritySign = bufferData[i];
				if (prioritySign.edge != source.m_Owner)
				{
					continue;
				}
				switch (prioritySign.sign)
				{
				case PrioritySignType.Priority:
					return -1;
				case PrioritySignType.Yield:
					return 1;
				case PrioritySignType.Stop:
					return 2;
				}
			}
			return yield;
		}

		/// <summary>Stands in front of the game's CreateNodeLane (renamed CreateNodeLaneVanilla
		/// by the port script), so every call the game's code makes goes through here. Outside a
		/// source group with connectors it passes straight on.</summary>
		private bool CreateNodeLane(int jobIndex, ref int nodeLaneIndex, ref Unity.Mathematics.Random random, ref float curviness, ref bool isSkipped, Entity owner, LaneBuffer laneBuffer, NativeList<MiddleConnection> middleConnections, ConnectPosition sourcePosition, ConnectPosition targetPosition, CompositionFlags intersectionFlags, uint group, ushort laneIndex, bool isUnsafe, bool isForbidden, bool isTemp, bool trackOnly, int yield, Temp ownerTemp, bool isTurn, bool isRight, bool isGentle, bool isUTurn, bool isRoundabout, bool isLeftLimit, bool isRightLimit, bool isMergeLeft, bool isMergeRight, bool fixedTangents, RoadTypes roadPassThrough)
		{
			if (laneBuffer.m_Tlm.m_Recording[0] != 0 && !trackOnly && !isRoundabout && ((sourcePosition.m_LaneData.m_Flags | targetPosition.m_LaneData.m_Flags) & LaneFlags.Master) == 0)
			{
				TlmPendingLane value = new TlmPendingLane
				{
					m_Source = sourcePosition,
					m_Target = targetPosition,
					m_IntersectionFlags = intersectionFlags,
					m_RoadPassThrough = roadPassThrough,
					m_Group = group,
					m_Yield = yield,
					m_IsUnsafe = isUnsafe,
					m_IsForbidden = isForbidden,
					m_IsTurn = isTurn,
					m_IsRight = isRight,
					m_IsGentle = isGentle,
					m_IsUTurn = isUTurn,
					m_IsLeftLimit = isLeftLimit,
					m_IsRightLimit = isRightLimit,
					m_IsMergeLeft = isMergeLeft,
					m_IsMergeRight = isMergeRight,
					m_IsCustom = false,
					m_Counts = laneIndex != 0 && laneIndex != 16383
				};
				laneBuffer.m_Tlm.m_Pending.Add(in value);
				return false;
			}
			return CreateNodeLaneVanilla(jobIndex, ref nodeLaneIndex, ref random, ref curviness, ref isSkipped, owner, laneBuffer, middleConnections, sourcePosition, targetPosition, intersectionFlags, group, laneIndex, isUnsafe, isForbidden, isTemp, trackOnly, yield, ownerTemp, isTurn, isRight, isGentle, isUTurn, isRoundabout, isLeftLimit, isRightLimit, isMergeLeft, isMergeRight, fixedTangents, roadPassThrough);
		}

		private static bool TlmIsSource(LaneConnector connector, ConnectPosition position)
		{
			return connector.sourceEdge == position.m_Owner && connector.sourceLane == position.m_LaneData.m_Index;
		}

		private static bool TlmIsTarget(LaneConnector connector, ConnectPosition position)
		{
			return connector.targetEdge == position.m_Owner && connector.targetLane == position.m_LaneData.m_Index;
		}

		private static bool TlmHasConnectors(DynamicBuffer<LaneConnector> connectors, ConnectPosition source)
		{
			for (int i = 0; i < connectors.Length; i++)
			{
				if (TlmIsSource(connectors[i], source))
				{
					return true;
				}
			}
			return false;
		}

		private static int TlmIndexOf(NativeList<ConnectPosition> buffer, ConnectPosition position)
		{
			for (int i = 0; i < buffer.Length; i++)
			{
				ConnectPosition connectPosition = buffer[i];
				if (connectPosition.m_Owner == position.m_Owner && connectPosition.m_LaneData.m_Index == position.m_LaneData.m_Index && connectPosition.m_IsEnd == position.m_IsEnd)
				{
					return i;
				}
			}
			return -1;
		}

		/// <summary>Called before the game builds the connections of one source group. Starts
		/// recording when a lane of the group has connectors. Tool previews (temporary copies
		/// of a junction) are left to the game: the connectors live on the real node, and the
		/// real node is rebuilt, with them, when the preview is applied.</summary>
		private void TlmBeginGroup(Entity owner, LaneBuffer laneBuffer, NativeList<ConnectPosition> sourceBuffer, NativeList<ConnectPosition> targetBuffer, CompositionFlags intersectionFlags, bool isTemp)
		{
			laneBuffer.m_Tlm.m_Pending.Clear();
			laneBuffer.m_Tlm.m_BlockedGroups.Clear();
			NativeArray<int> recording = laneBuffer.m_Tlm.m_Recording;
			recording[0] = 0;
			if (isTemp || sourceBuffer.Length == 0 || targetBuffer.Length == 0)
			{
				return;
			}
			bool flag = m_TlmConnectors.TryGetBuffer(owner, out var bufferData) && bufferData.Length != 0 && m_TlmCity.IsOn(Feature.LaneConnectors);
			bool flag2 = m_TlmArrows.TryGetBuffer(owner, out var bufferData2) && bufferData2.Length != 0;
			for (int i = 0; i < sourceBuffer.Length && (flag || flag2); i++)
			{
				ConnectPosition source = sourceBuffer[i];
				if ((flag && TlmHasConnectors(bufferData, source)) || (flag2 && TlmArrowsOf(bufferData2, source) != 0))
				{
					recording[0] = 1;
					return;
				}
			}
			if (m_TlmCity.IsOn(Feature.JunctionRestrictions))
			{
				JunctionRuleFlags rules = JunctionRuleFlags.None;
				if (m_TlmRules.TryGetBuffer(owner, out var bufferData3))
				{
					rules = TlmRulesOf(bufferData3, sourceBuffer[0]);
				}
				if (TlmLaneRules(rules, intersectionFlags) != JunctionRuleFlags.None)
				{
					recording[0] = 1;
					return;
				}
			}
			// No lane of the group has arrows or connectors, or the loop above had returned.
			if (TlmTurningLanes(sourceBuffer, targetBuffer, intersectionFlags))
			{
				recording[0] = 1;
			}
		}

		/// <summary>Where the junction policies apply: what the game itself calls an
		/// intersection, without roundabouts and level crossings. A point where a road only
		/// bends or changes type is left to the game, and so is a dead end, whose turnaround is
		/// the only way out.</summary>
		private static bool TlmIsJunction(CompositionFlags intersectionFlags)
		{
			return (intersectionFlags.m_General & (CompositionFlags.General.Intersection | CompositionFlags.General.Roundabout | CompositionFlags.General.LevelCrossing)) == CompositionFlags.General.Intersection;
		}

		/// <summary>The lane rules (JunctionRuleFlags.Lanes) one approach is built with: the
		/// player's where set, otherwise the city's policy. The player's "allow" and "ban" win
		/// over the U-turn policy, LaneChange and NoLaneChange over the lane-change policy.
		/// With both policies at their defaults this is the player's flags and nothing else.</summary>
		private JunctionRuleFlags TlmLaneRules(JunctionRuleFlags flags, CompositionFlags intersectionFlags)
		{
			JunctionRuleFlags junctionRuleFlags = flags & JunctionRuleFlags.Lanes;
			if (!TlmIsJunction(intersectionFlags))
			{
				return junctionRuleFlags;
			}
			if ((flags & (JunctionRuleFlags.AllowUTurn | JunctionRuleFlags.BanUTurn)) == 0)
			{
				int num = m_TlmCity.Get(PolicyId.UTurns);
				if (num == CityPolicies.kUTurnNever)
				{
					junctionRuleFlags |= JunctionRuleFlags.BanUTurn;
				}
				else if (num == CityPolicies.kUTurnAlways)
				{
					junctionRuleFlags |= JunctionRuleFlags.AllowUTurn;
				}
			}
			if ((flags & (JunctionRuleFlags.LaneChange | JunctionRuleFlags.NoLaneChange)) == 0 && m_TlmCity.IsSet(PolicyId.LaneChange))
			{
				junctionRuleFlags |= JunctionRuleFlags.LaneChange;
			}
			return junctionRuleFlags;
		}

		/// <summary>The directions in which a road leaves the junction for this source group
		/// (ArrowDirection bits; U-turns do not count), and how many car lanes the group has:
		/// what LaneArrowUtils.Collect works out for the tool, with the test TlmApplyArrows uses.</summary>
		private byte TlmAvailable(NativeList<ConnectPosition> sourceBuffer, NativeList<ConnectPosition> targetBuffer, out int laneCount)
		{
			float3 float5 = default;
			float2 float6 = default;
			laneCount = 0;
			for (int i = 0; i < sourceBuffer.Length; i++)
			{
				ConnectPosition connectPosition = sourceBuffer[i];
				if (TlmIsCarLane(connectPosition))
				{
					float5 += connectPosition.m_Position;
					float6 += math.normalizesafe(connectPosition.m_Tangent.xz);
					laneCount++;
				}
			}
			if (laneCount == 0)
			{
				return 0;
			}
			float5 /= (float)laneCount;
			float6 = math.normalizesafe(float6);
			byte b = 0;
			int num = 0;
			while (num < targetBuffer.Length)
			{
				ushort groupIndex = targetBuffer[num].m_GroupIndex;
				float3 float7 = default;
				float2 float8 = default;
				int num2 = 0;
				int j;
				for (j = num; j < targetBuffer.Length; j++)
				{
					ConnectPosition connectPosition2 = targetBuffer[j];
					if (connectPosition2.m_GroupIndex != groupIndex)
					{
						break;
					}
					if (TlmIsCarLane(connectPosition2))
					{
						float7 += connectPosition2.m_Position;
						float8 += math.normalizesafe(connectPosition2.m_Tangent.xz);
						num2++;
					}
				}
				if (num2 != 0)
				{
					float7 /= (float)num2;
					bool right;
					bool gentle;
					bool uturn;
					bool flag = NetUtils.IsTurn(float5.xz, float6, float7.xz, math.normalizesafe(float8), out right, out gentle, out uturn);
					if (!uturn)
					{
						b |= (byte)((!flag) ? 2 : (right ? 4 : 1));
					}
				}
				num = j;
			}
			return b;
		}

		/// <summary>Whether the dedicated-turning-lanes policy gives this source group a layout:
		/// the policy is on, the node is a junction, the road is not one the game builds by
		/// highway rules (splits and merges there are no turns), and LaneArrowUtils has a
		/// layout for its lanes and directions. The caller has made sure that no lane of the
		/// group has arrows or connectors of the player's.</summary>
		private bool TlmTurningLanes(NativeList<ConnectPosition> sourceBuffer, NativeList<ConnectPosition> targetBuffer, CompositionFlags intersectionFlags)
		{
			if (!m_TlmCity.IsSet(PolicyId.DedicatedTurningLanes) || !TlmIsJunction(intersectionFlags) || sourceBuffer.Length < 2 || sourceBuffer.Length > 32)
			{
				return false;
			}
			if ((sourceBuffer[0].m_CompositionData.m_RoadFlags & Game.Prefabs.RoadFlags.UseHighwayRules) != 0)
			{
				return false;
			}
			int laneCount;
			byte available = TlmAvailable(sourceBuffer, targetBuffer, out laneCount);
			return LaneArrowUtils.FirstLayoutArrow(laneCount, (ArrowDirection)available, m_LeftHandTraffic, 0) != ArrowDirection.None;
		}

		private static byte TlmArrowsOf(DynamicBuffer<LaneArrow> arrows, ConnectPosition source)
		{
			for (int i = 0; i < arrows.Length; i++)
			{
				LaneArrow laneArrow = arrows[i];
				if (laneArrow.edge == source.m_Owner && laneArrow.lane == source.m_LaneData.m_Index)
				{
					return (byte)laneArrow.directions;
				}
			}
			return 0;
		}

		private static JunctionRuleFlags TlmRulesOf(DynamicBuffer<JunctionRule> rules, ConnectPosition source)
		{
			for (int i = 0; i < rules.Length; i++)
			{
				if (rules[i].edge == source.m_Owner)
				{
					return rules[i].flags;
				}
			}
			return JunctionRuleFlags.None;
		}

		private static bool TlmHasPending(NativeList<TlmPendingLane> pending, int sourceIndex, int targetIndex)
		{
			for (int i = 0; i < pending.Length; i++)
			{
				TlmPendingLane tlmPendingLane = pending[i];
				if (tlmPendingLane.m_SourceIndex == sourceIndex && tlmPendingLane.m_TargetIndex == targetIndex)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>Junction rules of one source group (Components/JunctionRule), after the
		/// arrows. U-turn carriageways (found as in TlmApplyArrows): a ban removes the group's
		/// connections there; an allowance adds one, from the lane nearest the median to the
		/// nearest lane of the opposite carriageway, when none is left. Carriageways straight
		/// ahead, with the lane-change rule: every connection gets a sibling to the lane on
		/// either side of its target, marked unsafe and merging like the game's own splits, so
		/// vehicles prefer to stay in lane. Lanes with connectors take no part.</summary>
		private void TlmApplyRules(NativeList<TlmPendingLane> pending, NativeList<ConnectPosition> sourceBuffer, NativeList<ConnectPosition> targetBuffer, DynamicBuffer<LaneConnector> connectors, bool hasConnectors, JunctionRuleFlags rules, RoadTypes roadPassThrough, CompositionFlags intersectionFlags, int yield)
		{
			int length = sourceBuffer.Length;
			if (length > 32)
			{
				return;
			}
			uint num = 0u;
			float3 float5 = default;
			float2 float6 = default;
			int num2 = 0;
			for (int i = 0; i < length; i++)
			{
				ConnectPosition connectPosition = sourceBuffer[i];
				if (!TlmIsCarLane(connectPosition))
				{
					continue;
				}
				float5 += connectPosition.m_Position;
				float6 += math.normalizesafe(connectPosition.m_Tangent.xz);
				num2++;
				if (!hasConnectors || !TlmHasConnectors(connectors, connectPosition))
				{
					num |= 1u << i;
				}
			}
			if (num == 0)
			{
				return;
			}
			float5 /= (float)num2;
			float6 = math.normalizesafe(float6);
			int num3 = 0;
			while (num3 < targetBuffer.Length)
			{
				ushort groupIndex = targetBuffer[num3].m_GroupIndex;
				float3 float7 = default;
				float2 float8 = default;
				int num4 = 0;
				int j;
				for (j = num3; j < targetBuffer.Length; j++)
				{
					ConnectPosition connectPosition2 = targetBuffer[j];
					if (connectPosition2.m_GroupIndex != groupIndex)
					{
						break;
					}
					if (TlmIsCarLane(connectPosition2))
					{
						float7 += connectPosition2.m_Position;
						float8 += math.normalizesafe(connectPosition2.m_Tangent.xz);
						num4++;
					}
				}
				if (num4 != 0)
				{
					float7 /= (float)num4;
					bool right;
					bool gentle;
					bool uturn;
					bool flag = NetUtils.IsTurn(float5.xz, float6, float7.xz, math.normalizesafe(float8), out right, out gentle, out uturn);
					if (uturn && (rules & (JunctionRuleFlags.AllowUTurn | JunctionRuleFlags.BanUTurn)) != 0)
					{
						bool flag2 = false;
						for (int num5 = pending.Length - 1; num5 >= 0; num5--)
						{
							TlmPendingLane tlmPendingLane = pending[num5];
							if (tlmPendingLane.m_Target.m_GroupIndex != groupIndex || (num & (1u << tlmPendingLane.m_SourceIndex)) == 0 || !TlmIsCarLane(tlmPendingLane.m_Target))
							{
								continue;
							}
							if ((rules & JunctionRuleFlags.BanUTurn) != 0 || tlmPendingLane.m_IsForbidden)
							{
								pending.RemoveAtSwapBack(num5);
							}
							else
							{
								flag2 = true;
							}
						}
						if ((rules & JunctionRuleFlags.BanUTurn) == 0 && !flag2)
						{
							// A U-turn to the right leaves from the rightmost lane.
							int num6 = TlmNthBit(num, right ? (math.countbits(num) - 1) : 0);
							ConnectPosition connectPosition3 = sourceBuffer[num6];
							int num7 = -1;
							float num8 = float.MaxValue;
							for (int k = num3; k < j; k++)
							{
								ConnectPosition connectPosition4 = targetBuffer[k];
								float num9 = math.distancesq(connectPosition4.m_Position.xz, connectPosition3.m_Position.xz);
								if (TlmIsCarLane(connectPosition4) && (connectPosition3.m_RoadTypes & connectPosition4.m_RoadTypes) != 0 && num9 < num8)
								{
									num7 = k;
									num8 = num9;
								}
							}
							if (num7 >= 0)
							{
								ConnectPosition connectPosition5 = targetBuffer[num7];
								TlmPendingLane value = new TlmPendingLane
								{
									m_Source = connectPosition3,
									m_Target = connectPosition5,
									m_IntersectionFlags = intersectionFlags,
									m_RoadPassThrough = roadPassThrough,
									m_Group = (uint)(connectPosition3.m_GroupIndex | (connectPosition5.m_GroupIndex << 16)),
									m_Yield = yield,
									m_SourceIndex = num6,
									m_TargetIndex = num7,
									m_IsUnsafe = true,
									m_IsTurn = true,
									m_IsRight = right,
									m_IsGentle = gentle,
									m_IsUTurn = true,
									m_IsCustom = true,
									m_Counts = true
								};
								pending.Add(in value);
							}
						}
					}
					else if (!flag && (rules & JunctionRuleFlags.LaneChange) != 0)
					{
						int length2 = pending.Length;
						for (int l = 0; l < length2; l++)
						{
							TlmPendingLane tlmPendingLane2 = pending[l];
							if (tlmPendingLane2.m_Target.m_GroupIndex != groupIndex || !tlmPendingLane2.m_Counts || tlmPendingLane2.m_IsForbidden || (num & (1u << tlmPendingLane2.m_SourceIndex)) == 0 || !TlmIsCarLane(tlmPendingLane2.m_Target))
							{
								continue;
							}
							for (int m = -1; m <= 1; m += 2)
							{
								int num10 = tlmPendingLane2.m_TargetIndex + m;
								if (num10 < num3 || num10 >= j || TlmHasPending(pending, tlmPendingLane2.m_SourceIndex, num10))
								{
									continue;
								}
								ConnectPosition connectPosition6 = targetBuffer[num10];
								if (!TlmIsCarLane(connectPosition6) || (tlmPendingLane2.m_Source.m_RoadTypes & connectPosition6.m_RoadTypes) == 0)
								{
									continue;
								}
								TlmPendingLane value2 = tlmPendingLane2;
								value2.m_Target = connectPosition6;
								value2.m_TargetIndex = num10;
								value2.m_IsUnsafe = true;
								value2.m_IsLeftLimit = false;
								value2.m_IsRightLimit = false;
								value2.m_IsMergeLeft = m < 0;
								value2.m_IsMergeRight = m > 0;
								value2.m_IsCustom = true;
								value2.m_Counts = false;
								pending.Add(in value2);
							}
						}
					}
				}
				num3 = j;
			}
		}

		// The lanes the arrow tool shows: LaneConnectorUtils.CollectLaneEnds lists the same ones.
		private static bool TlmIsCarLane(ConnectPosition position)
		{
			return (position.m_RoadTypes & RoadTypes.Car) != 0 && (position.m_LaneData.m_Flags & LaneFlags.Road) != 0;
		}

		private static int TlmNthBit(uint mask, int n)
		{
			for (int i = 0; i < 32; i++)
			{
				if ((mask & (1u << i)) != 0 && n-- == 0)
				{
					return i;
				}
			}
			return -1;
		}

		private static int TlmNthCarLane(NativeList<ConnectPosition> buffer, int start, int end, int n)
		{
			for (int i = start; i < end; i++)
			{
				if (TlmIsCarLane(buffer[i]) && n-- == 0)
				{
					return i;
				}
			}
			return -1;
		}

		/// <summary>Lane arrows of one source group. For each target carriageway: which way it
		/// lies (the same test LaneArrowUtils.Direction makes for the tool), which lanes the game
		/// led there and which lanes the arrows want there. Where the two differ, the recorded
		/// connections of car lanes to that carriageway are replaced by a left-to-right pairing
		/// of the wanted lanes with its lanes. Lanes with connectors take no part. U-turns are
		/// only ever taken away, never added.</summary>
		private void TlmApplyArrows(NativeList<TlmPendingLane> pending, NativeList<ConnectPosition> sourceBuffer, NativeList<ConnectPosition> targetBuffer, DynamicBuffer<LaneConnector> connectors, bool hasConnectors, DynamicBuffer<LaneArrow> arrows, bool policy, RoadTypes roadPassThrough, CompositionFlags intersectionFlags, int yield, out int closed)
		{
			// Left (1) or right (4) when the arrows leave no lane into a carriageway on that
			// side that the game led lanes into: TlmMarkClosed.
			closed = 0;
			int length = sourceBuffer.Length;
			if (length > 32)
			{
				return;
			}
			// policy: the group has no arrows of the player's (arrows is not read) and gets
			// those of the first turning-lane layout.
			int laneCount = 0;
			byte available = 0;
			if (policy)
			{
				available = TlmAvailable(sourceBuffer, targetBuffer, out laneCount);
			}
			int num16 = 0;
			NativeArray<byte> nativeArray = new NativeArray<byte>(length, Allocator.Temp);
			uint num = 0u;
			bool flag = false;
			float3 float5 = default;
			float2 float6 = default;
			int num2 = 0;
			for (int i = 0; i < length; i++)
			{
				ConnectPosition connectPosition = sourceBuffer[i];
				if (!TlmIsCarLane(connectPosition))
				{
					continue;
				}
				float5 += connectPosition.m_Position;
				float6 += math.normalizesafe(connectPosition.m_Tangent.xz);
				num2++;
				if (hasConnectors && TlmHasConnectors(connectors, connectPosition))
				{
					continue;
				}
				num |= 1u << i;
				nativeArray[i] = (policy ? ((byte)LaneArrowUtils.FirstLayoutArrow(laneCount, (ArrowDirection)available, m_LeftHandTraffic, num16++)) : TlmArrowsOf(arrows, connectPosition));
				flag |= nativeArray[i] != 0;
			}
			if (!flag)
			{
				nativeArray.Dispose();
				return;
			}
			float5 /= (float)num2;
			float6 = math.normalizesafe(float6);
			int num3 = 0;
			while (num3 < targetBuffer.Length)
			{
				ushort groupIndex = targetBuffer[num3].m_GroupIndex;
				float3 float7 = default;
				float2 float8 = default;
				int num4 = 0;
				int j;
				for (j = num3; j < targetBuffer.Length; j++)
				{
					ConnectPosition connectPosition2 = targetBuffer[j];
					if (connectPosition2.m_GroupIndex != groupIndex)
					{
						break;
					}
					if (TlmIsCarLane(connectPosition2))
					{
						float7 += connectPosition2.m_Position;
						float8 += math.normalizesafe(connectPosition2.m_Tangent.xz);
						num4++;
					}
				}
				if (num4 != 0)
				{
					float7 /= (float)num4;
					bool right;
					bool gentle;
					bool uturn;
					bool flag2 = NetUtils.IsTurn(float5.xz, float6, float7.xz, math.normalizesafe(float8), out right, out gentle, out uturn);
					byte b = (byte)((!flag2) ? 2 : (right ? 4 : 1));
					uint num5 = 0u;
					for (int k = 0; k < pending.Length; k++)
					{
						TlmPendingLane tlmPendingLane = pending[k];
						if (tlmPendingLane.m_Target.m_GroupIndex == groupIndex && tlmPendingLane.m_Counts && !tlmPendingLane.m_IsForbidden && (num & (1u << tlmPendingLane.m_SourceIndex)) != 0 && TlmIsCarLane(tlmPendingLane.m_Target))
						{
							num5 |= 1u << tlmPendingLane.m_SourceIndex;
						}
					}
					uint num6 = 0u;
					for (int l = 0; l < length; l++)
					{
						uint num7 = 1u << l;
						if ((num & num7) == 0)
						{
							continue;
						}
						if (nativeArray[l] == 0)
						{
							num6 |= num5 & num7;
						}
						else if ((nativeArray[l] & b) != 0 && (!uturn || (num5 & num7) != 0))
						{
							num6 |= num7;
						}
					}
					if (num6 == 0 && num5 != 0 && flag2 && !uturn)
					{
						closed |= b;
					}
					if (num6 != num5)
					{
						for (int num8 = pending.Length - 1; num8 >= 0; num8--)
						{
							TlmPendingLane tlmPendingLane2 = pending[num8];
							if (tlmPendingLane2.m_Target.m_GroupIndex == groupIndex && (num & (1u << tlmPendingLane2.m_SourceIndex)) != 0 && TlmIsCarLane(tlmPendingLane2.m_Target))
							{
								pending.RemoveAtSwapBack(num8);
							}
						}
						int num9 = math.countbits(num6);
						// Left turns pair from the left, right turns from the right, straight on
						// from the median, so the spare lanes of the wider side merge or split
						// at the far edge of the pairing.
						bool flag3 = b == 1 || (b == 2 && !m_LeftHandTraffic);
						int num10 = math.max(num9, num4);
						int num11 = math.min(num9, num4);
						for (int m = 0; m < num10 && num9 != 0; m++)
						{
							int num12 = math.min(m, num9 - 1);
							int num13 = math.min(m, num4 - 1);
							if (!flag3)
							{
								num12 = num9 - 1 - num12;
								num13 = num4 - 1 - num13;
							}
							int num14 = TlmNthBit(num6, num12);
							int num15 = TlmNthCarLane(targetBuffer, num3, j, num13);
							ConnectPosition connectPosition3 = sourceBuffer[num14];
							ConnectPosition connectPosition4 = targetBuffer[num15];
							if ((connectPosition3.m_RoadTypes & connectPosition4.m_RoadTypes) == 0)
							{
								continue;
							}
							bool flag4 = m >= num11;
							TlmPendingLane value = new TlmPendingLane
							{
								m_Source = connectPosition3,
								m_Target = connectPosition4,
								m_IntersectionFlags = intersectionFlags,
								m_RoadPassThrough = roadPassThrough,
								m_Group = (uint)(connectPosition3.m_GroupIndex | (connectPosition4.m_GroupIndex << 16)),
								m_Yield = yield,
								m_SourceIndex = num14,
								m_TargetIndex = num15,
								m_IsUnsafe = flag4,
								m_IsTurn = flag2,
								m_IsRight = right,
								m_IsGentle = gentle,
								m_IsUTurn = uturn,
								m_IsLeftLimit = num14 == 0 && num15 == 0,
								m_IsRightLimit = num14 == length - 1 && num15 == targetBuffer.Length - 1,
								m_IsMergeLeft = flag4 && !flag3,
								m_IsMergeRight = flag4 && flag3,
								m_IsCustom = true,
								m_Counts = true
							};
							pending.Add(in value);
						}
					}
				}
				num3 = j;
			}
			nativeArray.Dispose();
		}

		/// <summary>The game's turn-ban sign. SecondaryObjectSystem puts NoTurnLeft (NoTurnRight)
		/// on the post next to a junction lane that carries CarLaneFlags.LeftLimit (RightLimit)
		/// and does not turn that way, when a road lies on that side and no other lane at the
		/// post turns that way. The game sets the limit flag on the connection from the group's
		/// outermost lane to the outermost target lane, which is the turn the arrows took away,
		/// so the flag moves to the outermost connection that is left. The flag does nothing
		/// else to a junction lane.</summary>
		private static void TlmMarkClosed(NativeList<TlmPendingLane> pending, int closed)
		{
			int num = -1;
			int num2 = -1;
			for (int i = 0; i < pending.Length; i++)
			{
				TlmPendingLane tlmPendingLane = pending[i];
				if (tlmPendingLane.m_IsForbidden || !TlmIsCarLane(tlmPendingLane.m_Source) || !TlmIsCarLane(tlmPendingLane.m_Target))
				{
					continue;
				}
				if (num < 0 || tlmPendingLane.m_SourceIndex < pending[num].m_SourceIndex || (tlmPendingLane.m_SourceIndex == pending[num].m_SourceIndex && tlmPendingLane.m_TargetIndex < pending[num].m_TargetIndex))
				{
					num = i;
				}
				if (num2 < 0 || tlmPendingLane.m_SourceIndex > pending[num2].m_SourceIndex || (tlmPendingLane.m_SourceIndex == pending[num2].m_SourceIndex && tlmPendingLane.m_TargetIndex > pending[num2].m_TargetIndex))
				{
					num2 = i;
				}
			}
			if ((closed & 1) != 0 && num >= 0)
			{
				TlmPendingLane value = pending[num];
				value.m_IsLeftLimit = true;
				pending[num] = value;
			}
			if ((closed & 4) != 0 && num2 >= 0)
			{
				TlmPendingLane value2 = pending[num2];
				value2.m_IsRightLimit = true;
				pending[num2] = value2;
			}
		}

		/// <summary>Called right after the game has gone through one source group. Does nothing
		/// unless TlmBeginGroup started recording; then it creates the group's real lanes.
		/// <paramref name="sourceBuffer"/> and <paramref name="targetBuffer"/> are the lists the
		/// game just sorted left to right, so an index in them is a lane's place in the row.</summary>
		private void TlmEndGroup(int jobIndex, ref int nodeLaneIndex, ref Unity.Mathematics.Random random, Entity owner, LaneBuffer laneBuffer, NativeList<MiddleConnection> middleConnections, NativeParallelHashSet<ConnectionKey> createdConnections, NativeList<ConnectPosition> sourceBuffer, NativeList<ConnectPosition> targetBuffer, RoadTypes roadPassThrough, CompositionFlags intersectionFlags, bool isTemp, Temp ownerTemp, int yield)
		{
			NativeArray<int> recording = laneBuffer.m_Tlm.m_Recording;
			if (recording[0] == 0)
			{
				return;
			}
			recording[0] = 0;
			NativeList<TlmPendingLane> pending = laneBuffer.m_Tlm.m_Pending;
			bool flag6 = m_TlmConnectors.TryGetBuffer(owner, out var connectors) && m_TlmCity.IsOn(Feature.LaneConnectors);
			bool flag7 = m_TlmArrows.TryGetBuffer(owner, out var bufferData);

			// The game's connections stay for lanes without connectors and go for lanes with.
			for (int num = pending.Length - 1; num >= 0; num--)
			{
				TlmPendingLane value = pending[num];
				value.m_SourceIndex = TlmIndexOf(sourceBuffer, value.m_Source);
				value.m_TargetIndex = TlmIndexOf(targetBuffer, value.m_Target);
				if (value.m_SourceIndex < 0 || value.m_TargetIndex < 0 || (flag6 && TlmHasConnectors(connectors, value.m_Source)))
				{
					pending.RemoveAtSwapBack(num);
				}
				else
				{
					pending[num] = value;
				}
			}

			// The turning-lane policy, for a group in which the player has set nothing.
			bool flag8 = TlmTurningLanes(sourceBuffer, targetBuffer, intersectionFlags);
			for (int num7 = 0; num7 < sourceBuffer.Length && flag8; num7++)
			{
				ConnectPosition source = sourceBuffer[num7];
				flag8 = !(flag6 && TlmHasConnectors(connectors, source)) && !(flag7 && TlmArrowsOf(bufferData, source) != 0);
			}
			int closed = 0;
			if (flag7 || flag8)
			{
				TlmApplyArrows(pending, sourceBuffer, targetBuffer, connectors, flag6, bufferData, flag8, roadPassThrough, intersectionFlags, yield, out closed);
			}
			if (m_TlmCity.IsOn(Feature.JunctionRestrictions))
			{
				JunctionRuleFlags flags = JunctionRuleFlags.None;
				if (m_TlmRules.TryGetBuffer(owner, out var bufferData4))
				{
					flags = TlmRulesOf(bufferData4, sourceBuffer[0]);
				}
				JunctionRuleFlags junctionRuleFlags = TlmLaneRules(flags, intersectionFlags);
				if (junctionRuleFlags != JunctionRuleFlags.None)
				{
					TlmApplyRules(pending, sourceBuffer, targetBuffer, connectors, flag6, junctionRuleFlags, roadPassThrough, intersectionFlags, yield);
				}
			}

			// The player's connections. A connector whose lanes are not in this group's lists
			// (the road changed, or it belongs to another group) matches nothing here.
			for (int i = 0; i < sourceBuffer.Length && flag6; i++)
			{
				ConnectPosition connectPosition = sourceBuffer[i];
				for (int j = 0; j < connectors.Length; j++)
				{
					LaneConnector connector = connectors[j];
					if (!TlmIsSource(connector, connectPosition))
					{
						continue;
					}
					for (int k = 0; k < targetBuffer.Length; k++)
					{
						ConnectPosition connectPosition2 = targetBuffer[k];
						if (!TlmIsTarget(connector, connectPosition2) || (connectPosition.m_RoadTypes & connectPosition2.m_RoadTypes) == 0)
						{
							continue;
						}
						bool isTurn = IsTurn(connectPosition, connectPosition2, out var right, out var gentle, out var uturn);
						TlmPendingLane value2 = new TlmPendingLane
						{
							m_Source = connectPosition,
							m_Target = connectPosition2,
							m_IntersectionFlags = intersectionFlags,
							m_RoadPassThrough = roadPassThrough,
							m_Group = (uint)(connectPosition.m_GroupIndex | (connectPosition2.m_GroupIndex << 16)),
							m_Yield = yield,
							m_SourceIndex = i,
							m_TargetIndex = k,
							m_IsTurn = isTurn,
							m_IsRight = right,
							m_IsGentle = gentle,
							m_IsUTurn = uturn,
							m_IsLeftLimit = i == 0 && k == 0,
							m_IsRightLimit = i == sourceBuffer.Length - 1 && k == targetBuffer.Length - 1,
							m_IsCustom = true,
							m_Counts = true
						};
						pending.Add(in value2);
						break;
					}
				}
			}

			if (closed != 0)
			{
				TlmMarkClosed(pending, closed);
			}

			// The game added to these counters while its calls were being recorded; they are
			// set again below from what is really created.
			for (int l = 0; l < targetBuffer.Length; l++)
			{
				ConnectPosition value3 = targetBuffer[l];
				value3.m_UnsafeCount = 0;
				value3.m_ForbiddenCount = 0;
				value3.m_SkippedCount = 0;
				targetBuffer[l] = value3;
			}

			pending.Sort<TlmPendingLane, TlmPendingComparer>(default);
			int num2 = 0;
			while (num2 < pending.Length)
			{
				uint group = pending[num2].m_Group;
				ushort num3 = 0;
				bool flag = false;
				bool flag2 = false;
				bool flag3 = false;
				bool flag4 = false;
				int num4 = -1;
				int m;
				for (m = num2; m < pending.Length; m++)
				{
					TlmPendingLane value4 = pending[m];
					if (value4.m_Group != group)
					{
						break;
					}
					float curviness = -1f;
					bool isSkipped = false;
					if (CreateNodeLaneVanilla(jobIndex, ref nodeLaneIndex, ref random, ref curviness, ref isSkipped, owner, laneBuffer, middleConnections, value4.m_Source, value4.m_Target, value4.m_IntersectionFlags, group, ++num3, value4.m_IsUnsafe, value4.m_IsForbidden, isTemp, trackOnly: false, value4.m_Yield, ownerTemp, value4.m_IsTurn, value4.m_IsRight, value4.m_IsGentle, value4.m_IsUTurn, isRoundabout: false, value4.m_IsLeftLimit, value4.m_IsRightLimit, value4.m_IsMergeLeft, value4.m_IsMergeRight, fixedTangents: false, value4.m_RoadPassThrough))
					{
						createdConnections.Add(new ConnectionKey(value4.m_Source, value4.m_Target));
					}
					if (!value4.m_Counts)
					{
						continue;
					}
					num4 = value4.m_TargetIndex;
					if (value4.m_IsCustom)
					{
						flag = true;
					}
					if (isSkipped)
					{
						flag2 = true;
					}
					else if (value4.m_IsForbidden)
					{
						flag3 = true;
					}
					else if (value4.m_IsUnsafe && value4.m_IsUTurn && !value4.m_IsMergeLeft && !value4.m_IsMergeRight)
					{
						flag4 = true;
					}
				}
				// What the master lane of this pair becomes, in the game's own terms: a
				// zero-length connection ("skipped") joins the two roads directly; forbidden
				// and unsafe are path-finding penalties, which a connection the player drew
				// on purpose lifts.
				if (num4 >= 0)
				{
					ConnectPosition value5 = targetBuffer[num4];
					if (flag2)
					{
						value5.m_SkippedCount = 1;
					}
					else if (flag3 && !flag)
					{
						value5.m_UnsafeCount = 1;
						value5.m_ForbiddenCount = 1;
					}
					else if (flag4 && !flag)
					{
						value5.m_UnsafeCount = 1;
					}
					targetBuffer[num4] = value5;
				}
				num2 = m;
			}

			// Target carriageways this group no longer reaches.
			NativeList<ushort> blockedGroups = laneBuffer.m_Tlm.m_BlockedGroups;
			for (int n = 0; n < targetBuffer.Length; n++)
			{
				ushort groupIndex = targetBuffer[n].m_GroupIndex;
				bool flag5 = false;
				for (int num6 = 0; num6 < blockedGroups.Length; num6++)
				{
					if (blockedGroups[num6] == groupIndex)
					{
						flag5 = true;
						break;
					}
				}
				for (int num5 = 0; num5 < pending.Length; num5++)
				{
					if (pending[num5].m_Target.m_GroupIndex == groupIndex)
					{
						flag5 = true;
						break;
					}
				}
				if (!flag5)
				{
					blockedGroups.Add(in groupIndex);
				}
			}
			pending.Clear();
		}

		/// <summary>Whether the source group just built must get no master lane to this target
		/// carriageway, because the player's connectors left no lane leading there.</summary>
		private bool TlmGroupBlocked(LaneBuffer laneBuffer, ConnectPosition targetPosition)
		{
			NativeList<ushort> blockedGroups = laneBuffer.m_Tlm.m_BlockedGroups;
			for (int i = 0; i < blockedGroups.Length; i++)
			{
				if (blockedGroups[i] == targetPosition.m_GroupIndex)
				{
					return true;
				}
			}
			return false;
		}
	}
}

}
