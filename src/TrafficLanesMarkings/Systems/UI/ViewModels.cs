using System;

namespace TrafficLanesMarkings.Systems.UI
{
    // Binding payloads. GenericUIWriter serializes field names verbatim, so they are camelCase
    // and must match the interfaces in useToolbar.ts, useToolState.ts and usePinnedStyles.ts.

    /// <summary>The TLM tools, in toolbar order, and the tool box key's press count.</summary>
    public class ToolbarVM
    {
        public ToolButtonVM[] tools = Array.Empty<ToolButtonVM>();
        // Presses of the tool box key so far, plus one (TLMToolHotkeySystem.ToolboxToggleTick);
        // React opens or closes the box when it changes. Never 0 once C# has pushed: 0 is
        // React's placeholder before the first value arrives.
        public int toolboxTick;
    }

    public class ToolButtonVM
    {
        // TLMToolSystemBase.ToolKey; the UI picks icon and tooltip by it.
        public string key = "";
        public bool active;
    }

    /// <summary>Saved rectangle of the tool box, in UI pixels from the top-left corner.
    /// x = -1 means the player never moved it (the UI uses its default spot); w and h 0 mean
    /// "fit the content".</summary>
    public class ToolboxLayoutVM
    {
        public int x = -1;
        public int y = -1;
        public int w;
        public int h;
    }

    /// <summary>One icon anchored to a point in the world, already projected (CSS px, origin
    /// top-left). <c>source</c> is the tool's index in the toolbar and <c>id</c> the tool's
    /// own id for the icon; together they identify the icon between pushes. <c>kind</c> is a
    /// WorldIconKind value; <c>highlight</c> marks the icon under the cursor.</summary>
    public class WorldIconVM
    {
        public int source;
        public int id;
        public int kind;
        public bool highlight;
        /// <summary>Short text drawn over the picture; empty for none.</summary>
        public string label = "";
        public float x;
        public float y;
        public float scale = 1f;
    }

    /// <summary>The Speed Limits window: whether the tool is active, its modes, the speeds on
    /// offer in the current unit and the one picked (-1 = back to the road's own speed,
    /// 0 = no limit). <c>typeMode</c>: a click sets the default for a road type; it wins over
    /// <c>laneMode</c>. <c>naSigns</c>: the city's signs are North American, so the window
    /// draws upright signs. <c>underground</c>: the tool works on tunnels and subways.</summary>
    public class SpeedPaletteVM
    {
        public bool active;
        public bool laneMode;
        public bool mph;
        public int pick;
        public int[] values = Array.Empty<int>();
        public bool typeMode;
        public bool naSigns;
        public bool underground;
    }

    /// <summary>The Timed Traffic Lights window (TLMUISystem.TrafficLights.cs); mirrored by
    /// TimedLightsVM in hooks/useTrafficLights.ts. <c>state</c>: "none" (no program),
    /// "manual" or "timed". <c>phase</c> is TrafficLightPhase; <c>elapsed</c> the seconds
    /// spent in it. <c>wait</c> and <c>flow</c> are the vehicles the adaptive timing last
    /// compared, for the whole group. <c>follow</c>: the program runs or is tested and
    /// <c>editStep</c> moves on with it. <c>removeArmed</c>: the next press of Remove or of
    /// the reset key removes the program.</summary>
    public class TimedLightsVM
    {
        public bool active;
        public bool selected;
        public string state = "none";
        public int approaches;
        public bool inGroup;
        public int groupSize;
        public bool groupMode;
        public bool running;
        public bool test;
        public int currentStep;
        public int nextStep;
        public int phase;
        public float elapsed;
        public float wait;
        public float flow;
        public int editStep;
        public bool follow;
        public bool removeArmed;
        public TimedStepVM[] steps = Array.Empty<TimedStepVM>();
        public bool hasClipboard;
        public bool canPaste;
    }

    /// <summary>One step: its name (empty for the default), times in seconds and how many
    /// lights are green in it at the selected junction.</summary>
    public class TimedStepVM
    {
        public string name = "";
        public int min;
        public int max;
        public int green;
    }

    /// <summary>The Adjust Roads panel (TLMUISystem.AdjustRoads.cs); mirrored by AdjustRoadsVM
    /// in hooks/useAdjustRoads.ts. <c>name</c> is the first street's name, <c>streets</c> how
    /// many streets the route runs along. <c>ring</c>: a closed ring of one-way roads, where
    /// the roundabout buttons are offered. <c>ringSpeed</c>: the speed the ring button would
    /// set, in the player's unit (0: none). <c>bundles</c> is indexed by Bundle.</summary>
    public class AdjustRoadsVM
    {
        public bool active;
        public bool hasRoute;
        public string name = "";
        public int streets;
        public int roads;
        public int lengthM;
        public int junctions;
        public bool closed;
        public bool ring;
        public int ringSpeed;
        public bool ringSpeedMph;
        public AdjustBundleVM[] bundles = Array.Empty<AdjustBundleVM>();
        /// <summary>The last press; <c>serial</c> 0 before the first.</summary>
        public AdjustReportVM report = new AdjustReportVM();
    }

    /// <summary>One bundle button: <c>offered</c> it has something to do on the route,
    /// <c>on</c> every rule it writes is there (the button removes them), <c>items</c> how
    /// many rules it covers.</summary>
    public class AdjustBundleVM
    {
        public bool offered;
        public bool on;
        public int items;
    }

    /// <summary>What a bundle button did: junctions and roads changed, what was skipped and
    /// why, and the tool keys of the parts left out because their feature is off.</summary>
    public class AdjustReportVM
    {
        public int serial;
        public int bundle;
        public bool removed;
        public int junctions;
        public int roads;
        public AdjustSkipVM[] skipped = Array.Empty<AdjustSkipVM>();
        public string[] off = Array.Empty<string>();
    }

    public class AdjustSkipVM
    {
        public string reason = "";
        public int count;
    }

    /// <summary>What the hints panel shows: the active tool, the key of its current hint and
    /// the key of a transient message. Empty strings when there is none.</summary>
    public class ToolHintVM
    {
        public string tool = "";
        public string hint = "";
        public string message = "";
    }

    /// <summary>Settings the UI reads: whether the hints panel is shown, whether the tool box is
    /// locked in place, and the opacity of world icons in (0, 1].</summary>
    public class UiOptionsVM
    {
        public bool hintsVisible = true;
        public bool toolboxLocked = false;
        public float overlayOpacity = 1f;
    }

    /// <summary>The city window (mods/city-window.tsx): feature switches, policies and the
    /// state of the maintenance actions. <c>available</c> is false while no city is loaded;
    /// <c>filePath</c> is where Export writes and Import reads, <c>markingsFilePath</c> the
    /// same for the markings.</summary>
    public class CityWindowVM
    {
        public bool available;
        public CityFeatureVM[] features = Array.Empty<CityFeatureVM>();
        public CityPolicyVM[] policies = Array.Empty<CityPolicyVM>();
        public bool busy;
        public CityResultVM result = new CityResultVM();
        public string filePath = "";
        public string markingsFilePath = "";
    }

    /// <summary>One feature switch. <c>key</c> is the ToolKey of its tool; <c>locked</c>
    /// means the tool is not running this session whatever the switch says.</summary>
    public class CityFeatureVM
    {
        public string key = "";
        public bool on = true;
        public bool locked;
    }

    /// <summary>One policy from CityPolicies: <c>group</c> is a PolicyGroup value,
    /// <c>kind</c> a PolicyKind value, <c>choices</c> the option names of a Choice.</summary>
    public class CityPolicyVM
    {
        public string key = "";
        public int group;
        public int kind;
        public int value;
        public int min;
        public int max;
        public int step = 1;
        public string[] choices = Array.Empty<string>();
    }

    /// <summary>What the last maintenance action did: its key (empty for none), two counts,
    /// a file path or error text, and for a failure its kind ("noFile", "io", "format").
    /// <c>serial</c> changes with every new result.</summary>
    public class CityResultVM
    {
        public string action = "";
        public bool ok;
        public int a;
        public int b;
        public string detail = "";
        public string error = "";
        public int serial;
    }

    /// <summary>Pinned style ids for the UI dropdowns.</summary>
    public class PinnedStylesVM
    {
        public int[] lineStyles = Array.Empty<int>();
        public int[] areaStyles = Array.Empty<int>();
    }

    /// <summary>Everything the panel renders except the camera-dependent popover anchors
    /// (those travel as <see cref="SegmentPointVM"/>).</summary>
    public class PanelStateVM
    {
        public bool isActive;
        public int toolState;
        public int areaVertexCount;
        public int currentAreaStyle;
        public int selectedNodeIndex = -1;
        public int currentStyle;
        public bool vanillaHidden;
        public int lastClickedLine = -1;
        public int lastClickedTick;
        public int hoveredLineInGame = -1;
        public int hoveredAreaInGame = -1;
        public LineVM[] lines = Array.Empty<LineVM>();
        public AreaVM[] areas = Array.Empty<AreaVM>();
        // Markings from traffic rules: the junction's MarkingAutoMode (0 automatic, 1 manual)
        // and the global option.
        public int autoMode;
        public bool autoGlobalOn = true;
        // One per road entering the junction, in ConnectedEdge order.
        public ApproachVM[] approaches = Array.Empty<ApproachVM>();
        // The dot picked as the start of a line (SourceSelected), and its sideways offset.
        public bool hasSourceDot;
        public float sourceDotOffsetM;
        // A selected road instead of a junction (-1 = none; selectedNodeIndex is then the same
        // edge, the owner of the drawn lines and areas): the game's lines left to right, whether
        // anything is set on it, and the result of the last Shift+click along the stretch.
        public int selectedEdgeIndex = -1;
        public RoadLineVM[] roadLines = Array.Empty<RoadLineVM>();
        public bool roadHasSettings;
        public int stretchApplied;
        public int stretchSkipped;
        public int stretchTick;
        // Copy and paste of a junction's or a road's markings: what the buttons can do now,
        // whether there is a copy of the other kind (a junction's with a road selected, or the
        // reverse), whether Paste waits for its second press, whether rotate (on a road: flip)
        // is off only because no other way round would write anything (pasteNoOtherWay), and
        // the result of the last paste or rotate here (pasteShown false: there is none to
        // show): lines and fills pasted, dots moved, choices set for the game's lines along a
        // road, and how many of all those were skipped.
        public bool canCopyMarkings;
        public bool canPasteMarkings;
        public bool pasteWrongKind;
        public bool pasteArmed;
        public bool canRotateMarkings;
        public bool pasteNoOtherWay;
        public bool pasteShown;
        public int pasteApplied;
        public int pasteMovedDots;
        public int pasteLineChoices;
        public int pasteSkipped;
        public int pasteTick;
        // Named presets (saved copies, shared by all cities): the names of those that fit the
        // selection, a junction's for a junction and a road's for a road; the preset whose
        // paste waits for its second click (there are markings here already); the name a save
        // waits to replace; and a counter that goes up with every save. Empty strings for none.
        public string[] presets = Array.Empty<string>();
        public string presetArmed = "";
        public string presetSaveArmed = "";
        public int presetSavedTick;
        // Named templates (settings of a line or of a fill, shared by all cities): the line
        // templates and the fill templates, by name; the one picked for the next line and the
        // one for the next fill; the name a save waits to replace, and whether that is a fill
        // template's; and a counter that goes up with every save. Empty strings for none.
        public LineTemplateVM[] lineTemplates = Array.Empty<LineTemplateVM>();
        public FillTemplateVM[] fillTemplates = Array.Empty<FillTemplateVM>();
        public string lineTemplate = "";
        public string fillTemplate = "";
        public string templateSaveArmed = "";
        public bool templateSaveArmedFill;
        public int templateSavedTick;
    }

    /// <summary>A line template: its name, MarkingStyle and curvature in percent (as LineVM.curv).</summary>
    public class LineTemplateVM
    {
        public string name = "";
        public int style;
        public int curv;
    }

    /// <summary>A fill template: its name and the fill settings as AreaVM gives them. Angle,
    /// spacing and line style count for stripes, grid and chevron only.</summary>
    public class FillTemplateVM
    {
        public string name = "";
        public int styleId;
        public int fillKind;
        public int fillAngle;
        public float fillSpacing;
        public int fillLineStyle;
    }

    public class RoadLineVM
    {
        public int rowIndex;
        // -1 the game's own, -2 hidden, otherwise the MarkingStyle it is painted with.
        public int choice;
        // Something is painted along it now.
        public bool painted;
    }

    public class ApproachVM
    {
        public int approachIndex;
        public bool hideCrosswalk;
    }

    public class LineVM
    {
        public int lineIndex;
        public int style;
        public int curv;
        public SegmentVM[] segments = Array.Empty<SegmentVM>();
    }

    public class SegmentVM
    {
        public int lineIndex;
        public int segmentIndex; // dense per-line counter, stable within one topology pass
        public float tStart;
        public float tEnd;
        public bool visible;
        public int style;
        public float lengthM;
    }

    public class AreaVM
    {
        public int areaIndex;
        public int styleId;
        public bool visible;
        public int vertexCount;
        public int pieceCount;
        public int visiblePieces;
        // MarkingFillKind, angle in whole degrees, spacing in metres, line style.
        public int fillKind;
        public int fillAngle;
        public float fillSpacing;
        public int fillLineStyle;
    }

    /// <summary>Screen anchor of one in-world popover (CSS px, origin top-left). Segment
    /// anchors carry (lineIndex, segmentIndex); area anchors carry areaIndex with the segment
    /// fields at -1. A popover without an anchor is hidden.</summary>
    public class SegmentPointVM
    {
        public int lineIndex;
        public int segmentIndex;
        public int areaIndex = -1;
        public float x;
        public float y;
        // Camera-distance popover scale in [0.65, 1], see PopoverScale.
        public float scale = 1f;
    }
}
