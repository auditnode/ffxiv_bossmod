namespace BossMod.Shadowbringers.Raid.E04STitan;

// Eden's Gate: Sepulture (Savage) - CFC 690, territory 856.
// Sources:
// - Action ids/names/shapes: game Action sheet (via xivapi), cross-checked against cactbot e4s.ts / e4s.txt.
// - OIDs: community reports from Debug > Actors (BossmodReborn-TC fork); they follow the same numbering
//   pattern as the normal-mode module (0x298C/D/E -> 0x298F..0x2992). TODO: verify in a replay.
public enum OID : uint
{
    Boss = 0x298F, // Titan (phase 1 + armor phases)
    BossMaximum = 0x2990, // Titan Maximum (phase 2), appears north after Orogenesis
    BombBoulder = 0x2991, // R1.300-3.900
    MassiveBoulder = 0x2992, // rocks dropped by Crumbling Down, used as cover for Seismic Wave
    GraniteGaol = 0x2A4F, // prison spawned after Rock Throw
    Helper = 0x233C,
}

public enum AID : uint
{
    // phase 1 - Titan
    Stonecrusher = 0x4116, // Boss->player, 5.0s cast, range 5 circle, first of three hits
    StonecrusherFollowup = 0x4143, // Boss->player, no cast, range 5 circle, hits 2 and 3
    WeightOfTheLand = 0x4105, // Boss->self, 2.1s cast, visual
    PulseOfTheLand = 0x4106, // Helper->location, no cast, 10x10 tile (yellow marker, icon 00B9)
    ForceOfTheLand = 0x4107, // Helper->location, no cast, 10x10 tile (orange stack marker, icon 00BA)
    WeightOfTheLandAOE = 0x4108, // Helper->self, 5.0s cast, range 10 width 10 rect
    WeightOfTheLandLong = 0x44D0, // Helper->self, 11.0s cast, range 10 width 10 rect
    PulseOfTheLandVisual = 0x46A4, // Boss->self, 5.0s cast
    BombBoulders = 0x4109, // Boss->self, 5.0s cast, visual
    Explosion = 0x410A, // BombBoulder->self, 5.0s cast, range 10 circle
    EvilEarth = 0x410B, // Boss->self, 4.1s cast, visual
    EvilEarthAOE = 0x410C, // Helper->self, 5.0s cast, range 10 width 10 rect
    Aftershock = 0x410D, // Helper->self, no cast, range 10 width 10 rect
    CrumblingDown = 0x410E, // Boss->self, 5.0s cast, visual
    CrumblingDownAOE = 0x410F, // MassiveBoulder->self, 5.0s cast, range 60 circle (proximity)
    SeismicWave = 0x4110, // Boss->self, 4.0s cast, range 100 circle, line of sight
    CobaltBomb = 0x4111, // Boss->self, 3.0s cast, visual
    CobaltExplosion = 0x4112, // BombBoulder->self, 5.0s cast, range 22 circle
    Geocrush = 0x4113, // Boss->self, 5.0s cast, range 100 circle, knockback
    VoiceOfTheLand = 0x4114, // Boss->self, 4.0s cast, raidwide
    BuryA = 0x4141, // BombBoulder->self, no cast, range 3 circle
    BuryB = 0x4142, // BombBoulder->self, no cast, range 3 circle

    EarthenGauntlets = 0x40E6, // Boss->self, no cast, gauntlets form start
    EarthenArmorGauntletsEnd = 0x40E7, // Boss->self, no cast
    EarthenWheels = 0x40E8, // Boss->self, no cast, wheels form start
    EarthenArmorWheelsEnd = 0x40E9, // Boss->self, no cast

    MassiveLandslide = 0x4117, // Boss->self, no cast, the gauntlet slam
    MassiveLandslideAOE1 = 0x4118, // Helper->self, no cast, range 42 width 22 rect
    MassiveLandslideAOE2 = 0x4119, // Helper->self, no cast, range 42 width 22 rect
    Landslide = 0x411A, // Boss->location, 4.4s cast, jump
    LandslideAOE = 0x411B, // Helper->self, 5.0s cast, range 100 width 20 cross
    LeftwardLandslide = 0x411C, // Boss->self, 3.0s cast, range 21 width 77 rect
    RightwardLandslide = 0x411D, // Boss->self, 3.0s cast, range 21 width 77 rect

    FaultLine = 0x411E, // Boss->location, 3.0s cast, width 8 charge
    FaultZone = 0x411F, // Boss->location, no cast
    FaultZoneAOE = 0x4120, // Helper->self, no cast, range 42 width 52 rect, the sideways push
    Magnitude50 = 0x4121, // Boss->self, 3.0s cast, donut

    Orogenesis = 0x4371, // transition

    // phase 2 - Titan Maximum
    TectonicUplift = 0x4122, // BossMaximum->self, 6.0s cast, visual
    TectonicUpliftAOE = 0x4123, // Helper->self, 7.0s cast, range 20 width 20 rect (raised quadrants)
    EarthenFury = 0x4124, // BossMaximum->self, 6.0s cast, raidwide
    EarthenFuryBleed = 0x413A, // BossMaximum->self, 6.0s cast, raidwide + bleed
    EarthenFuryEnrage = 0x4140, // BossMaximum->self, 10.0s cast
    PlateFractureFR = 0x4125, // BossMaximum->self, 7.6s cast, front-right
    PlateFractureBR = 0x4126, // BossMaximum->self, 7.6s cast, back-right
    PlateFractureBL = 0x4127, // BossMaximum->self, 7.6s cast, back-left
    PlateFractureFL = 0x4128, // BossMaximum->self, 7.6s cast, front-left
    PlateFractureAOE = 0x43EA, // Helper->self, 9.6s cast, range 20 width 20 rect, removes the quadrant
    WeightOfTheWorldAOE = 0x4129, // Helper->location, no cast, 10x10 tile (blue marker, icon 00BB)
    WeightOfTheWorldAOE2 = 0x46C6, // Helper->location, no cast, 10x10 tile
    WeightOfTheWorld = 0x442B, // BossMaximum->self, 5.0s cast, visual
    Tumult = 0x412A, // BossMaximum->self, 3.6s cast, raidwide, first of five hits
    TumultRest = 0x412B, // BossMaximum->self, no cast, raidwide
    RockThrow = 0x412D, // BossMaximum->self, 3.0s cast, Granite Gaol markers
    EarthenFistLR = 0x412F, // BossMaximum->self, 7.0s cast, left then right
    EarthenFistRL = 0x4130, // BossMaximum->self, 7.0s cast, right then left
    EarthenFistLL = 0x4131, // BossMaximum->self, 7.0s cast, left twice
    EarthenFistRR = 0x4132, // BossMaximum->self, 7.0s cast, right twice
    EarthenFistHit1 = 0x43C9, // Helper->self, 0.7s cast, range 42 width 22 rect, always the east half (111,79); knockback 50y forward
    EarthenFistHit2 = 0x43CA, // Helper->self, 0.7s cast, range 42 width 22 rect, always the west half (89,79); knockback 50y forward
    DualEarthenFists = 0x4135, // BossMaximum->self, 4.3s cast, visual
    DualEarthenFistsKB = 0x4136, // Helper->self, 5.0s cast, range 100 circle, knockback
    EarthenAnguish = 0x4137, // BossMaximum->player, no cast, untelegraphed tankbuster after the blue marker
    Megalith = 0x4138, // BossMaximum->player, 5.0s cast, shared physical tankbuster
}

public enum IconID : uint
{
    CrumblingDown = 0x0017, // drop a rock
    Megalith = 0x005D,
    PulseOfTheLand = 0x00B9, // yellow
    ForceOfTheLand = 0x00BA, // orange
    WeightOfTheWorld = 0x00BB, // blue, applies magic vulnerability
    GraniteGaol = 0x00BF,
}
