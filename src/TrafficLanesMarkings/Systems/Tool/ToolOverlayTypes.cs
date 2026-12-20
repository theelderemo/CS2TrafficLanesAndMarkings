using Unity.Mathematics;
using UnityEngine;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>Which pass is asking a tool for its icons.</summary>
    public enum OverlayLevel
    {
        /// <summary>The tool is the active tool: show everything it has to say about nearby
        /// junctions and segments, default values included.</summary>
        Active,
        /// <summary>The tool box is open but another tool (or none) is active: show only what
        /// the player changed from the default, as a reminder. Not clickable.</summary>
        Persistent,
    }

    /// <summary>Picture drawn for a <see cref="WorldIcon"/>. The numbers are part of the UI
    /// contract (hooks/worldIcons.ts maps them to image files); add at the end.</summary>
    public enum WorldIconKind
    {
        None = 0,
        TrafficLightOff = 1,
        TrafficLightOn = 2,
        TrafficLightLocked = 3,
        /// <summary>Pedestrian crossing present, as the game built it.</summary>
        CrossingDefault = 4,
        /// <summary>No pedestrian crossing, as the game built it.</summary>
        CrossingNone = 5,
        /// <summary>Pedestrian crossing removed by the player.</summary>
        CrossingBanned = 6,
        /// <summary>Pedestrian crossing added by the player.</summary>
        CrossingAdded = 7,
        /// <summary>No sign and nothing built in: the game's ordinary right of way.</summary>
        SignNone = 8,
        /// <summary>No sign of the player's; the game makes this approach yield.</summary>
        SignBuiltInYield = 9,
        /// <summary>No sign of the player's; the game makes this approach stop.</summary>
        SignBuiltInStop = 10,
        SignPriority = 11,
        SignYield = 12,
        SignStop = 13,
        /// <summary>U-turn possible, as the game built it.</summary>
        UTurnDefault = 14,
        /// <summary>No U-turn, as the game built it.</summary>
        UTurnNone = 15,
        UTurnBanned = 16,
        UTurnAdded = 17,
        LaneChangeOff = 18,
        LaneChangeOn = 19,
        TurnOnRedNearOff = 20,
        TurnOnRedNearOn = 21,
        TurnOnRedFarOff = 22,
        TurnOnRedFarOn = 23,
        /// <summary>Speed sign, the road's own speed; the number is <see cref="WorldIcon.label"/>.</summary>
        SpeedDefault = 24,
        /// <summary>Speed sign, a limit the player set.</summary>
        SpeedSet = 25,
        /// <summary>No limit, set by the player. No number.</summary>
        SpeedUnlimited = 26,
        /// <summary>The two above in the look of a sign that counts in mph.</summary>
        SpeedDefaultMph = 27,
        SpeedSetMph = 28,
        /// <summary>Roadside parking allowed here.</summary>
        ParkingAllowed = 29,
        /// <summary>Roadside parking banned by the player.</summary>
        ParkingBanned = 30,
        /// <summary>Vehicle Restrictions: a vehicle kind allowed on a lane group, and the
        /// same kind banned by the player.</summary>
        VehicleCar = 31,
        VehicleCarBanned = 32,
        VehicleTaxi = 33,
        VehicleTaxiBanned = 34,
        VehicleBus = 35,
        VehicleBusBanned = 36,
        VehicleTruck = 37,
        VehicleTruckBanned = 38,
        VehicleService = 39,
        VehicleServiceBanned = 40,
        VehicleEmergency = 41,
        VehicleEmergencyBanned = 42,
        /// <summary>Marks a road that has vehicle restrictions.</summary>
        VehicleRestricted = 43,
        /// <summary>Junction Restrictions under a city policy: the rule is on because the
        /// policy says so (grey), or the player banned it here (red).</summary>
        LaneChangeDefaultOn = 44,
        LaneChangeBanned = 45,
        TurnOnRedNearDefaultOn = 46,
        TurnOnRedNearBanned = 47,
        TurnOnRedFarDefaultOn = 48,
        TurnOnRedFarBanned = 49,
        /// <summary>The player's yield and priority signs as a North American city shows them.</summary>
        SignYieldNA = 50,
        SignPriorityNA = 51,
        /// <summary>Speed sign, the city's default for the road type (green rim), round and in
        /// the upright look. Since the road-type defaults exist, the "Mph" kinds above and
        /// these two stand for the upright North American sign, chosen by the city's theme,
        /// not by the unit (the values keep their names: they are part of the UI contract).</summary>
        SpeedTypeDefault = 52,
        SpeedTypeDefaultMph = 53,
        /// <summary>Manual and Timed Traffic Lights: one light of a junction, red or green.</summary>
        SignalLeftRed = 54,
        SignalLeftGreen = 55,
        SignalAheadRed = 56,
        SignalAheadGreen = 57,
        SignalRightRed = 58,
        SignalRightGreen = 59,
        SignalUTurnRed = 60,
        SignalUTurnGreen = 61,
        SignalPedestrianRed = 62,
        SignalPedestrianGreen = 63,
        /// <summary>A junction under manual control.</summary>
        SignalProgramManual = 64,
        /// <summary>A junction with a timed program that is stopped, and one that runs.</summary>
        SignalProgramTimed = 65,
        SignalProgramRunning = 66,
        /// <summary>Gives the junction back to the game's own cycle.</summary>
        SignalAuto = 67,
    }

    /// <summary>An icon anchored to a point in the world. Tools hand these to the UI system
    /// (<see cref="TLMToolSystemBase.CollectIcons"/>), which projects them to the screen.</summary>
    public struct WorldIcon
    {
        /// <summary>Identifies the icon among the tool's icons from one frame to the next,
        /// so the UI moves an existing image instead of recreating it. An entity index, or a
        /// number built from one when an entity has several icons.</summary>
        public int id;
        public float3 position;
        public WorldIconKind kind;
        /// <summary>Drawn larger: the icon under the cursor.</summary>
        public bool highlight;
        /// <summary>Short text drawn over the picture (a speed), or null.</summary>
        public string label;
    }

    /// <summary>Sizes shared by the code that draws world icons and the tools that test the
    /// cursor against them.</summary>
    public static class WorldIconMetrics
    {
        /// <summary>Icon edge length at scale 1, in UI units (rem). Matches ICON_SIZE_REM in
        /// the UI's hooks/worldIcons.ts.</summary>
        public const float kSizeRem = 34f;

        /// <summary>The player's "Icon size" option (TLMSetting.IconSize) as a factor: 1 at
        /// 100 percent. Read each call, so a change on the options page applies at once.</summary>
        public static float SizeFactor
            => Mod.Settings == null ? 1f : math.clamp(Mod.Settings.IconSize / 100f, 0.5f, 1.5f);

        /// <summary>Icon scale by camera distance (the z of WorldToScreenPoint): full size up
        /// close, shrinking as the camera pulls away so a wide view is not buried in icons;
        /// then the player's size factor. Every icon the mod draws over the map, and every
        /// cursor test against one, goes through here, so the two always agree.</summary>
        public static float Scale(float screenZ)
            => math.clamp(math.sqrt(150f / math.max(screenZ, 1f)), 0.4f, 1f) * SizeFactor;

        /// <summary>Radius in screen pixels within which the cursor counts as being on an icon
        /// drawn at this scale. One UI unit is one pixel at 1080p and grows with the screen
        /// height; the player's UI scale setting is not known here, so the radius is a little
        /// generous.</summary>
        public static float HitRadiusPixels(float scale)
            => kSizeRem * 0.5f * scale * (Screen.height / 1080f) * 1.2f;
    }

    public enum HoverRingStyle
    {
        /// <summary>The cursor is over something a click will act on.</summary>
        Normal,
        /// <summary>The same, while the mouse button is held.</summary>
        Pressed,
        /// <summary>The cursor is over something the tool recognises but refuses.</summary>
        Locked,
        /// <summary>What the tool has selected; stays while the cursor is elsewhere.</summary>
        Selected,
    }

    /// <summary>A circle drawn on the ground by TLMToolOverlaySystem: around what the active
    /// tool is hovering, or around what it has selected.</summary>
    public struct HoverRing
    {
        public float3 position;
        public float diameter;
        public HoverRingStyle style;
    }
}
