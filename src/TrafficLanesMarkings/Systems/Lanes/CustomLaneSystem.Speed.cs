using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Unity.Entities;
using TrafficLanesMarkings.Components;

// TLM's speed limits (Components/SpeedLimit) and default speeds per road type
// (Components/RoadTypeSpeed) inside the lane system. The game gives every lane of a road the
// speed of the road's prefab: edge lanes directly, junction lanes as the mean of the two lanes
// they join. TlmSpeed stands at the three places where that prefab speed is handed out (port
// script, 5h) and returns, in this order, the lane's own limit, the road's limit, the city's
// default for the road type, else the prefab's speed. Because the value goes in as the lane's
// own default speed, everything the game derives from it follows: district speed modifiers,
// path-finding costs and the speed signs. With the Speed Limits feature switched off for the
// city (m_TlmCity), every lane gets the prefab's speed.
namespace TrafficLanesMarkings.Systems.Lanes
{

public partial class CustomLaneSystem
{
	private BufferLookup<SpeedLimit> m_TlmSpeedLookup;

	private bool m_TlmSpeedLookupCreated;

	private BufferLookup<SpeedLimit> TlmSpeedLookup()
	{
		if (!m_TlmSpeedLookupCreated)
		{
			m_TlmSpeedLookup = GetBufferLookup<SpeedLimit>(isReadOnly: true);
			m_TlmSpeedLookupCreated = true;
		}
		m_TlmSpeedLookup.Update(this);
		return m_TlmSpeedLookup;
	}

	private BufferLookup<RoadTypeSpeed> m_TlmTypeSpeedLookup;

	private bool m_TlmTypeSpeedLookupCreated;

	private CitySystem m_TlmCitySystem;

	/// <summary>The defaults per road type, a buffer on the city entity (RoadTypeSpeedSystem).</summary>
	private BufferLookup<RoadTypeSpeed> TlmTypeSpeedLookup()
	{
		if (!m_TlmTypeSpeedLookupCreated)
		{
			m_TlmTypeSpeedLookup = GetBufferLookup<RoadTypeSpeed>(isReadOnly: true);
			m_TlmTypeSpeedLookupCreated = true;
		}
		m_TlmTypeSpeedLookup.Update(this);
		return m_TlmTypeSpeedLookup;
	}

	private Entity TlmCityEntity()
	{
		if (m_TlmCitySystem == null)
		{
			m_TlmCitySystem = World.GetOrCreateSystemManaged<CitySystem>();
		}
		Entity city = m_TlmCitySystem.City;
		return city != Entity.Null && EntityManager.Exists(city) ? city : Entity.Null;
	}

	private partial struct UpdateLanesJob
	{
		/// <summary>The city's default for the road type of <paramref name="edge"/>, else
		/// <paramref name="speed"/> (the prefab's). The buffer is short (one entry per road
		/// type with a default) and only read for lanes being built.</summary>
		private float TlmTypeSpeed(Entity edge, float speed)
		{
			if (m_TlmCityEntity == Entity.Null || !m_TlmTypeSpeeds.TryGetBuffer(m_TlmCityEntity, out var defaults) || defaults.Length == 0)
			{
				return speed;
			}
			if (!m_PrefabRefData.TryGetComponent(edge, out var prefabRef))
			{
				return speed;
			}
			for (int i = 0; i < defaults.Length; i++)
			{
				if (defaults[i].prefab == prefabRef.m_Prefab)
				{
					return defaults[i].speed;
				}
			}
			return speed;
		}

		/// <summary>The speed for one lane of <paramref name="edge"/>: the lane's own limit,
		/// else the whole-road limit, else the city's default for the road type, else
		/// <paramref name="speed"/> (the prefab's). A path-finding lane (master) that stands
		/// for several driving lanes gets their mean when they differ.</summary>
		private float TlmSpeed(Entity edge, NetCompositionLane lane, float speed)
		{
			if (!m_TlmCity.IsOn(Feature.SpeedLimits))
			{
				return speed;
			}
			speed = TlmTypeSpeed(edge, speed);
			if (!m_TlmSpeeds.TryGetBuffer(edge, out var limits))
			{
				return speed;
			}
			bool anyLane = false;
			for (int i = 0; i < limits.Length; i++)
			{
				SpeedLimit limit = limits[i];
				if (limit.lane == SpeedLimit.kWholeRoad)
				{
					speed = limit.speed;
				}
				else if (limit.lane == lane.m_Index)
				{
					return limit.speed;
				}
				else
				{
					anyLane = true;
				}
			}
			if (!anyLane || (lane.m_Flags & LaneFlags.Master) == 0)
			{
				return speed;
			}
			if (!m_CompositionData.TryGetComponent(edge, out var composition) || !m_PrefabCompositionLanes.TryGetBuffer(composition.m_Edge, out var lanes))
			{
				return speed;
			}
			float sum = 0f;
			int count = 0;
			for (int j = 0; j < lanes.Length; j++)
			{
				NetCompositionLane other = lanes[j];
				if ((other.m_Flags & LaneFlags.Slave) == 0 || other.m_Group != lane.m_Group)
				{
					continue;
				}
				float value = speed;
				for (int k = 0; k < limits.Length; k++)
				{
					if (limits[k].lane == other.m_Index)
					{
						value = limits[k].speed;
						break;
					}
				}
				sum += value;
				count++;
			}
			return count > 0 ? sum / count : speed;
		}
	}
}

}
