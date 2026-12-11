using Godot;

namespace NavalWargame.Ships.PartDamage;

/// <summary>
/// Which parts of a ship come off, topple or tilt when a blast goes off near them (graphics only; the damage rules
/// keep their own numbers). Works on every ship model from part names: each mesh or node is sorted into a kind by the
/// name lists below (first list that matches wins), and every kind has its own reach. Reach is a scaled distance
/// (Hopkinson): metres from the blast divided by the cube root of the blast size in explosion units (1 = heavy
/// anti-ship missile, 0.3 = light missile, 0.05 = 57 mm shell), so a 57 mm shell reaches 0.37 of what a heavy missile
/// reaches. Spec: docs/specs/part_damage_design_spec.md. Shared file: res://ships/part_damage_settings.tres.
/// Every reach and speed is a Placeholder for Takeru to tune.
/// </summary>
[GlobalClass]
public partial class PartDamageSettings : Resource
{
    /// <summary>Parts come off, topple and tilt when blasts go off near them.</summary>
    [Export] public bool Enabled = true;
    /// <summary>Most loose pieces one blast throws; past this, nearby pieces are thrown together as bigger chunks. Placeholder.</summary>
    [Export(PropertyHint.Range, "4,80,1")] public int MaxPieces = 30;
    /// <summary>Reach is multiplied by this when ship structure stands between the blast and the part (it shields it). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,4,0.05")] public float ShieldFactor = 1.6f;
    /// <summary>Seconds over which one blast's pieces leave, nearest and lightest first. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float Stagger = 0.4f;

    [ExportGroup("Part names")]
    /// <summary>Comma list: meshes and nodes whose name contains any of these are never damaged by this system (hull, far LOD, glass, interiors).</summary>
    [Export] public string SkipNames = "_Far,Hull,Bulb,Skeg,Appendage,SonarDome,Glass,Interior,WaterMask,Lights,Spot_,Muzzle,Exhaust_,Crew,MG_Mount,Hole,Debris,Array";
    /// <summary>Comma list: guard rails, lifelines, nets, ladders (torn out in sections near the blast).</summary>
    [Export] public string RailNames = "Rail,Lifeline,Net,Stanchion,Ladder,Stair,Catwalk";
    /// <summary>Comma list: whip antennas, flag staffs, halyards (snap off and fly).</summary>
    [Export] public string WhipNames = "Whip,Staff,Halyard,Flag,Rigging";
    /// <summary>Comma list: boats, RHIBs, life rafts (blown off whole, float).</summary>
    [Export] public string BoatNames = "Boat,RHIB,Raft,Lifesaving,Workboat";
    /// <summary>Comma list: radomes and composite covers (shatter into shards).</summary>
    [Export] public string RadomeNames = "Dome,Radome,Cones";
    /// <summary>Comma list: masts (topple at a torn break near big blasts; their fittings fly off near smaller ones).</summary>
    [Export] public string MastNames = "Mast";
    /// <summary>Comma list: small fittings (fly off near the blast).</summary>
    [Export] public string FittingNames = "Fine_,Fitting,Gear,Detail,Bollard,Bitts,Davit,Searchlight,Tyre,Decoy,Locker,Pedestals,Fairlead";

    [ExportGroup("Reach (m per cube-root explosion unit)")]
    /// <summary>Whips and staffs within this scaled distance snap off. Spec: light parts within 12 m of a heavy missile. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float WhipReach = 12f;
    /// <summary>Rails within this scaled distance are torn out (spec: the nearest 2-6 m go). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float RailReach = 5f;
    /// <summary>Boats and rafts within this scaled distance are blown off. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float BoatReach = 12f;
    /// <summary>Radomes within this scaled distance shatter. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float RadomeReach = 12f;
    /// <summary>Small fittings within this scaled distance fly off. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float FittingReach = 9f;
    /// <summary>Radar antennas (spinning parts) within this scaled distance are torn off their pedestal. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float AntennaReach = 8f;
    /// <summary>Radar antennas within this scaled distance (but past the tear-off reach) stop and tilt 20-45 deg on their yoke. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float AntennaTiltReach = 16f;
    /// <summary>Gun and missile mounts within this scaled distance jam at an odd angle. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float MountJamReach = 12f;
    /// <summary>Gun and missile mounts within this scaled distance are lifted off their ring (only from a big enough blast). Spec: 1 EU within 5 m. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float MountTearReach = 5f;
    /// <summary>Smallest blast (explosion units) that can lift a mount off its ring. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float MountTearMinSize = 1f;
    /// <summary>Masts within this scaled distance topple at a torn break. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float MastToppleReach = 10f;
    /// <summary>Smallest blast (explosion units) that can topple a mast. Spec: a direct hit of 0.6 EU or more. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float MastToppleMinSize = 0.6f;

    [ExportGroup("Pieces")]
    /// <summary>Rails are torn into sections about this long (m). Spec: 2-6 m. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,8,0.1")] public float RailSection = 2.5f;
    /// <summary>Small fittings close together leave as one piece about this size (m). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,6,0.1")] public float FittingChunk = 1.2f;
    /// <summary>Radome shard size (m). Spec: 6-12 curved shards 0.5-2 m. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,4,0.1")] public float RadomeShard = 1.1f;
    /// <summary>Launch speed range of light pieces (whips, small fittings) at the blast and at the edge of their reach (m/s). Spec: 20-50. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,80,1")] public float LightSpeedNear = 45f;
    [Export(PropertyHint.Range, "0,80,1")] public float LightSpeedFar = 15f;
    /// <summary>Launch speed of rail sections and radome shards near / far (m/s). Spec: 8-25. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,80,1")] public float MediumSpeedNear = 22f;
    [Export(PropertyHint.Range, "0,80,1")] public float MediumSpeedFar = 8f;
    /// <summary>Launch speed of boats, antennas and mounts near / far (m/s). Spec: 3-12. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,80,1")] public float HeavySpeedNear = 11f;
    [Export(PropertyHint.Range, "0,80,1")] public float HeavySpeedFar = 3f;
    /// <summary>Tumble of light / medium / heavy pieces (turns per second). Spec: 3-6, 0.5-2, 0.2-0.6. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,10,0.05")] public float LightTumble = 4f;
    [Export(PropertyHint.Range, "0,10,0.05")] public float MediumTumble = 1.2f;
    [Export(PropertyHint.Range, "0,10,0.05")] public float HeavyTumble = 0.4f;
    /// <summary>Seconds a floating boat or raft drifts before it sinks. Placeholder.</summary>
    [Export(PropertyHint.Range, "5,600,5")] public float FloatTime = 120f;

    [ExportGroup("Mast topple")]
    /// <summary>Break height as a share of the mast's height, lowest and highest. Spec: lower third. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.05,0.9,0.01")] public float BreakLow = 0.25f;
    [Export(PropertyHint.Range, "0.05,0.9,0.01")] public float BreakHigh = 0.42f;
    /// <summary>Seconds the mast hangs before it starts to fall, leaning a few degrees. Spec: 0.5 s lattice, 3-6 s enclosed. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,8,0.1")] public float Hesitate = 0.8f;
    /// <summary>Lean during the hesitation (deg). Spec: 5-15. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,20,0.5")] public float HesitateLean = 6f;
    /// <summary>Height of the jagged tear above and below the break line (m). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float TearJag = 0.35f;
    /// <summary>How far the torn plating curls outward at the break (m). Spec: curled out 30-60 deg. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.02")] public float TearCurl = 0.22f;
    /// <summary>Mast pieces falling further than this (deg from upright) count as over the side: they hang by the torn plating, tip in the sea. Placeholder.</summary>
    [Export(PropertyHint.Range, "60,150,1")] public float OverSideDeg = 108f;

    [ExportGroup("Bending (m per cube-root explosion unit)")]
    /// <summary>Rail runs, stanchions and ladders that stay on lean away from the blast out to here. Spec: 0 by 15 m at 1 EU. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float RailBendReach = 15f;
    /// <summary>Lean of a stanchion next to the torn-out span, at RailReach (deg). Spec: 60-90 within 5 m. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float RailBendMax = 75f;
    /// <summary>Lean at RailBendMidDist (deg). Spec: 20-40 at 5-10 m. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float RailBendMid = 30f;
    [Export(PropertyHint.Range, "0,40,0.5")] public float RailBendMidDist = 10f;
    /// <summary>Stanchion spacing (m): runs lean in straight spans with kinks here. Spec: 1.5-2. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,4,0.05")] public float RailStanchion = 1.75f;
    /// <summary>Whips and flagstaffs that stay on are kinked out to here. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float WhipBendReach = 20f;
    /// <summary>Kink angle of a whip far out / close in (deg). Spec: 20-90. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float WhipBendMin = 20f;
    [Export(PropertyHint.Range, "0,120,1")] public float WhipBendMax = 90f;
    /// <summary>Barrels of a jammed mount bend by this much (deg). Spec: 5-15. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float BarrelBendMin = 5f;
    [Export(PropertyHint.Range, "0,30,0.5")] public float BarrelBendMax = 15f;

    /// <summary>Superstructure plating that faces the blast is dished in out to here. Spec: dish within 20 m at 1 EU (visible mainly close in). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float DentReach = 9f;
    /// <summary>Deepest dish at the blast centre (m, per cube-root EU). Spec: pillows 0.05-0.2 m, mast faces 0.3-0.8 m; pd9 critic: 0.2 m dish unreadable. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1.5,0.01")] public float DentDepth = 0.5f;
    /// <summary>Stiffener spacing: the plate pillows between frames this far apart (m). Spec: 0.6-0.8. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,2,0.05")] public float DentFrame = 0.7f;
    /// <summary>Share of the dish that pillows between frames (0 smooth dish, 1 all pillows). pd10 critic: pillows read as hammered plaster. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float DentPillow = 0.1f;
    /// <summary>Skipped meshes that may still be dished in (the hull shell): never cut or thrown, holes handle that.</summary>
    [Export] public string DentPlateNames = "Hull";
    /// <summary>Of those, the ones left alone (below the waterline or not plating).</summary>
    [Export] public string DentPlateSkip = "_Far,Bulb,Skeg,Appendage,SonarDome,WaterMask,Hole,Marking";
    /// <summary>Smallest blast that dents plating (explosion units). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float DentMinSize = 0.1f;

    [ExportGroup("Heat (soot, burn, tint; aluminium slump)")]
    /// <summary>Superstructure material per model folder, overriding the ship's hull metal: "folder=Steel|Aluminium|Composite", comma separated.
    /// Checked 2026-12-10: LCS-2 and Type 022 (Houbei) aluminium; Zumwalt DDG-1000/1001 composite deckhouse; the rest steel.</summary>
    [Export] public string SuperstructureByModel = "lcs2=Aluminium,houbei=Aluminium,zumwalt=Composite,jetski=Composite,test_boat=Composite";
    /// <summary>A blast scorches paint out to here (m per cube-root EU): soot near, brown, then faint yellowing. The spec's 35 m read as streaks over the whole ship at the hit (hx2), so marks start small and the fire grows them. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,60,0.5")] public float ScorchReach = 7f;
    /// <summary>A fire (strength 1) marks the structure out to here once grown (m). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,40,0.5")] public float FireReach = 12f;
    /// <summary>Fire marks reach this many times further UP than sideways (soot tongues 2-8 m up from openings). Placeholder.</summary>
    [Export(PropertyHint.Range, "1,5,0.1")] public float FireUpStretch = 2.2f;
    /// <summary>Seconds of fire until its marks reach full size. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,600,1")] public float FireGrowTime = 90f;
    /// <summary>Seconds of fire before paint burns off to bare steel / heat tint shows / aluminium goes chalky. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,600,1")] public float BurnOffTime = 60f;
    /// <summary>Glow on metal in the fire fades over this many seconds after it goes out (spec 20-40). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,120,1")] public float GlowFade = 30f;
    /// <summary>Steel plating near a fire buckles (small permanent pillows) after this many seconds (spec ~3 min). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,900,5")] public float BuckleTime = 150f;
    /// <summary>Depth of heat buckling (m). The spec's 0.02-0.08 was invisible from 45 m (hx2). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.3,0.005")] public float BuckleDepth = 0.15f;
    /// <summary>Aluminium: panels start to sag after this many seconds of fire, fully sagged at SagFull (spec 2-5 game minutes, compressed). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,900,5")] public float SagStart = 60f;
    [Export(PropertyHint.Range, "0,900,5")] public float SagFull = 180f;
    /// <summary>Aluminium sag between frames (m). Spec: 0.1-0.4. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float SagMax = 0.4f;
    /// <summary>Aluminium: the structure slumps down toward the steel deck from CollapseStart to CollapseFull (spec 10+ min, compressed). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1800,10")] public float CollapseStart = 200f;
    [Export(PropertyHint.Range, "0,1800,10")] public float CollapseFull = 420f;
    /// <summary>Share of its height a fully collapsed aluminium block loses near the fire (spec: down to 1-2 m above the deck). Placeholder.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float CollapseMax = 0.7f;
    /// <summary>Dev/test only: fire time runs this many times faster for heat marks (1 in play).</summary>
    [Export(PropertyHint.Range, "1,20,0.5")] public float HeatTimeScale = 1f;

    public static PartDamageSettings Shared => _shared ??=
        ResourceLoader.Exists(Path) ? GD.Load<PartDamageSettings>(Path) : new PartDamageSettings();
    private static PartDamageSettings _shared;
    public const string Path = "res://ships/part_damage_settings.tres";
}
