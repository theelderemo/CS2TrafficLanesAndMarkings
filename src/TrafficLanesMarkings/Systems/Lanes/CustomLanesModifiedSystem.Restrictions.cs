using Game.Common;
using Game.Pathfind;
using Game.Vehicles;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;

// TLM's part of the path-edge system: vehicle restrictions (Components/VehicleRestriction).
// Everything here is hand-written; the other half of this partial class
// (CustomLanesModifiedSystem.cs) is generated from the game's LanesModifiedSystem by
// tools/port-lanesmodifiedsystem.ps1, which inserts the calls to TlmRestrict ("TLM:" there).
//
// A path edge carries the vehicle types that may not use it (PathSpecification.m_RestrictedVehicles);
// the route planner drops such an edge for a request of one of those types
// (PathfindJobs.DisallowConnection). The game fills the field from the lane's prefab. TlmRestrict
// adds the types the player banned on that lane. A car lane has a second edge for taxi rides,
// which people plan with their own vehicle type; it is closed to everyone when taxis are
// banned and left alone otherwise, so banning cars does not stop a car owner taking a taxi.
// With the Vehicle Restrictions feature switched off for the city (m_TlmCity) nothing is added.
//
// The bus-lane policy (PolicyId.BusLanes, the same m_TlmCity) adds private cars and trucks to
// the banned types of every bus lane. The game only makes such a lane cost private traffic
// extra: PathUtils.GetCarDriveSpecification gives a PublicOnly car lane the ForbidPrivateTraffic
// rule (PathUtils.cs:975-978), a cost for the requests that do not ignore it, and no district
// policy sets that rule (LanesModifiedSystem.GetRuleFlags), so the rule on a road edge is the
// mark of a bus lane here. Taxis, buses, service and emergency vehicles keep their access.
namespace TrafficLanesMarkings.Systems.Lanes
{

public partial class CustomLanesModifiedSystem
{
	private ComponentLookup<Owner> m_TlmOwnerLookup;

	private BufferLookup<VehicleRestriction> m_TlmRestrictionLookup;

	private bool m_TlmLookupsCreated;

	private void TlmCreateLookups()
	{
		if (!m_TlmLookupsCreated)
		{
			m_TlmOwnerLookup = GetComponentLookup<Owner>(isReadOnly: true);
			m_TlmRestrictionLookup = GetBufferLookup<VehicleRestriction>(isReadOnly: true);
			m_TlmLookupsCreated = true;
		}
	}

	private ComponentLookup<Owner> TlmOwnerLookup()
	{
		TlmCreateLookups();
		m_TlmOwnerLookup.Update(this);
		return m_TlmOwnerLookup;
	}

	private BufferLookup<VehicleRestriction> TlmRestrictionLookup()
	{
		TlmCreateLookups();
		m_TlmRestrictionLookup.Update(this);
		return m_TlmRestrictionLookup;
	}

	/// <summary>The banned vehicle types of a lane, or none. The lane's index within its edge
	/// is in its middle path node.</summary>
	private static CarTypes TlmBanned(Entity lane, PathNode middleNode, ComponentLookup<Owner> owners, BufferLookup<VehicleRestriction> restrictions)
	{
		if (!owners.TryGetComponent(lane, out var owner) || !restrictions.TryGetBuffer(owner.m_Owner, out var buffer))
		{
			return CarTypes.None;
		}
		// Lanes along an edge keep their lane index in the low byte and a small segment
		// number above it; the edge's short connection lanes count down from 65535.
		int laneIndex = middleNode.GetLaneIndex();
		if ((laneIndex >> 8) >= 64)
		{
			return CarTypes.None;
		}
		int index = laneIndex & 0xFF;
		for (int i = 0; i < buffer.Length; i++)
		{
			if (buffer[i].lane == index)
			{
				return VehicleRestriction.ToCarTypes(buffer[i].banned);
			}
		}
		return CarTypes.None;
	}

	private static CarTypes TlmTaxiEdge(CarTypes banned)
	{
		return (banned & CarTypes.Taxi) != 0 ? (CarTypes)ushort.MaxValue : CarTypes.None;
	}

	/// <summary>The bus-lane policy's ban for one path edge: private cars and trucks on a bus
	/// lane, nothing anywhere else.</summary>
	private static CarTypes TlmBusLaneBan(in PathSpecification specification)
	{
		if ((specification.m_Methods & PathMethod.Road) == 0 || (specification.m_Rules & RuleFlags.ForbidPrivateTraffic) == 0)
		{
			return CarTypes.None;
		}
		return CarTypes.PersonalCar | CarTypes.DeliveryTruck | CarTypes.WorkCar;
	}

	private partial struct AddPathEdgeJob
	{
		private void TlmRestrict(ref CreateActionData action)
		{
			if (!m_TlmCity.IsOn(Feature.VehicleRestrictions))
			{
				return;
			}
			if (m_TlmCity.IsSet(PolicyId.BusLanes))
			{
				action.m_Specification.m_RestrictedVehicles |= TlmBusLaneBan(in action.m_Specification);
			}
			CarTypes banned = TlmBanned(action.m_Owner, action.m_MiddleNode, m_TlmOwners, m_TlmRestrictions);
			if (banned != CarTypes.None)
			{
				action.m_Specification.m_RestrictedVehicles |= banned;
				action.m_SecondarySpecification.m_RestrictedVehicles |= TlmTaxiEdge(banned);
			}
		}
	}

	private partial struct UpdatePathEdgeJob
	{
		private void TlmRestrict(ref UpdateActionData action)
		{
			if (!m_TlmCity.IsOn(Feature.VehicleRestrictions))
			{
				return;
			}
			if (m_TlmCity.IsSet(PolicyId.BusLanes))
			{
				action.m_Specification.m_RestrictedVehicles |= TlmBusLaneBan(in action.m_Specification);
			}
			CarTypes banned = TlmBanned(action.m_Owner, action.m_MiddleNode, m_TlmOwners, m_TlmRestrictions);
			if (banned != CarTypes.None)
			{
				action.m_Specification.m_RestrictedVehicles |= banned;
				action.m_SecondarySpecification.m_RestrictedVehicles |= TlmTaxiEdge(banned);
			}
		}
	}
}

}
