namespace BossMod.Shadowbringers.Raid.E04STitan;

// Generic mechanics: what to avoid. Solo-specific positioning and cooldowns are in E04STitanSolo.cs.

class VoiceOfTheLand(BossModule module) : Components.RaidwideCast(module, AID.VoiceOfTheLand);
class EarthenFury(BossModule module) : Components.RaidwideCast(module, AID.EarthenFury);
class EarthenFuryBleed(BossModule module) : Components.RaidwideCast(module, AID.EarthenFuryBleed, "Raidwide + bleed");
class Tumult(BossModule module) : Components.RaidwideCast(module, AID.Tumult, "Raidwide x5");

// solo: always on us, no tank swap
class Stonecrusher(BossModule module) : Components.SingleTargetCast(module, AID.Stonecrusher, "Tankbuster x3");
class Megalith(BossModule module) : Components.SingleTargetCast(module, AID.Megalith, "Shared tankbuster (solo: all on you)");

class WeightOfTheLand(BossModule module) : Components.GroupedAOEs(module, [AID.WeightOfTheLandAOE, AID.WeightOfTheLandLong], new AOEShapeRect(10, 5));
class EvilEarth(BossModule module) : Components.StandardAOEs(module, AID.EvilEarthAOE, new AOEShapeRect(10, 5), highlightImminent: true);

class Explosion(BossModule module) : Components.StandardAOEs(module, AID.Explosion, new AOEShapeCircle(10), highlightImminent: true);
class CobaltExplosion(BossModule module) : Components.StandardAOEs(module, AID.CobaltExplosion, new AOEShapeCircle(22));

class CrumblingDown(BossModule module) : Components.ProximityAOEs(module, AID.CrumblingDownAOE, 20);

class SeismicWave(BossModule module) : Components.GenericLineOfSightAOE(module, AID.SeismicWave, 100, false)
{
    private DateTime _activation;

    private IEnumerable<Actor> IntactBoulders() => Module.Enemies(OID.MassiveBoulder).Where(b => !b.IsDeadOrDestroyed && b.ModelState.AnimState2 == 0);

    private void Refresh()
    {
        var blockers = IntactBoulders().Select(b => (b.Position, 1.5f)).ToList();
        if (blockers.Count == 0)
        {
            Modify(null, []);
            return;
        }
        var activation = Module.PrimaryActor.CastInfo?.IsSpell(AID.SeismicWave) == true ? Module.CastFinishAt(Module.PrimaryActor.CastInfo) : _activation;
        Modify(Module.PrimaryActor.Position, blockers, activation);
    }

    public override void OnCastFinished(Actor caster, ActorCastInfo spell)
    {
        if ((AID)spell.Action.ID == AID.CrumblingDownAOE)
        {
            _activation = WorldState.FutureTime(8);
            Refresh();
        }
    }

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action == WatchedAction)
            Refresh();
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        if (spell.Action == WatchedAction)
        {
            NumCasts++;
            _activation = default;
            Modify(null, []);
        }
    }

    public override void OnActorModelStateChange(Actor actor, byte modelState, byte animState1, byte animState2)
    {
        if (actor.OID == (uint)OID.MassiveBoulder)
            Refresh();
    }

    public override void OnActorDestroyed(Actor actor)
    {
        if (actor.OID == (uint)OID.MassiveBoulder)
            Refresh();
    }
}

// TODO: the savage knockback distance is not verified; normal mode is 20.
class Geocrush(BossModule module) : Components.KnockbackFromCastTarget(module, AID.Geocrush, E04STitan.GeocrushDistance);

class Landslide(BossModule module) : Components.StandardAOEs(module, AID.LandslideAOE, new AOEShapeCross(40, 10));
class SideLandslide(BossModule module) : Components.GroupedAOEs(module, [AID.LeftwardLandslide, AID.RightwardLandslide], new AOEShapeRect(21, 38.5f));

class FaultLine(BossModule module) : Components.ChargeAOEs(module, AID.FaultLine, 4);
class Magnitude50(BossModule module) : Components.StandardAOEs(module, AID.Magnitude50, new AOEShapeDonut(5, 60));

// The wheels push. It has no cast bar in savage, so the lane is taken from Titan's position and facing
// once Earthen Wheels goes off, and it is cleared when the push resolves.
class FaultZoneKnockback(BossModule module) : Components.Knockback(module, AID.FaultZoneAOE)
{
    private DateTime _activation;

    public bool Active => _activation != default;
    public WPos LaneOrigin => Module.PrimaryActor.Position;
    public WDir LaneDir => Module.PrimaryActor.Rotation.ToDirection();

    public WPos NearestOnLane(WPos p)
    {
        var a = LaneOrigin - 40 * LaneDir;
        var b = LaneOrigin + 40 * LaneDir;
        var ab = b - a;
        var t = Math.Clamp((p - a).Dot(ab) / ab.LengthSq(), 0, 1);
        return a + t * ab;
    }

    public override IEnumerable<Source> Sources(int slot, Actor actor)
    {
        if (Active)
            yield return new(NearestOnLane(actor.Position), E04STitan.FaultZoneDistance, _activation);
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.EarthenWheels:
                _activation = WorldState.FutureTime(7); // TODO: verify timing; markers resolve ~7s after the form change
                break;
            case AID.FaultZoneAOE:
                _activation = default;
                ++NumCasts;
                break;
        }
    }

    public override void Update()
    {
        // fallback if the push event is missed
        if (Active && WorldState.CurrentTime > _activation.AddSeconds(4))
            _activation = default;
    }
}

// phase 2
// Two diagonally opposite quadrants rise. Solo plan: stay on a lower quadrant, so the raised ones stay forbidden
// until Earthen Fury brings the arena back to normal. TODO: verify the casts mark the raised (not the lower) quadrants.
class TectonicUplift(BossModule module) : Components.GenericAOEs(module, AID.TectonicUpliftAOE, "Stay on the lower platform!")
{
    private static readonly AOEShapeRect _shape = new(20, 10);
    private readonly List<AOEInstance> _raised = [];

    public override IEnumerable<AOEInstance> ActiveAOEs(int slot, Actor actor) => _raised;

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action == WatchedAction)
            _raised.Add(new(_shape, caster.Position, spell.Rotation, Module.CastFinishAt(spell)));
        else if ((AID)spell.Action.ID is AID.EarthenFury or AID.EarthenFuryBleed)
            _raised.Clear();
    }
}
// Each slam covers half of the arena (42x22 strip running south from y=79) and knocks whoever it hits 50y forward,
// i.e. off the platform, so it has to be dodged. The helper casts are only 0.7s, so both slams are predicted from
// Titan Maximum's 7s cast. From replays: 43C9 always hits the east half (x=111), 43CA the west half (x=89);
// slams land 1.1s and 4.2s after the main cast ends.
class EarthenFist(BossModule module) : Components.GenericAOEs(module, default, "GTFO from the fist!")
{
    private static readonly AOEShapeRect _shape = new(42, 11);
    private static readonly WPos _east = new(111, 79);
    private static readonly WPos _west = new(89, 79);
    private readonly List<AOEInstance> _slams = [];
    public IReadOnlyList<AOEInstance> Slams => _slams;

    // only the next slam: after it lands, the AI crosses over (or stays) for the second one
    public override IEnumerable<AOEInstance> ActiveAOEs(int slot, Actor actor) => _slams.Take(1);

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        (WPos first, WPos second)? sides = (AID)spell.Action.ID switch
        {
            AID.EarthenFistLR => (_east, _west),
            AID.EarthenFistRL => (_west, _east),
            AID.EarthenFistLL => (_east, _east),
            AID.EarthenFistRR => (_west, _west),
            _ => null
        };
        if (sides is var (first, second))
        {
            _slams.Clear();
            _slams.Add(new(_shape, first, default, Module.CastFinishAt(spell, 1.1f)));
            _slams.Add(new(_shape, second, default, Module.CastFinishAt(spell, 4.2f)));
        }
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        if ((AID)spell.Action.ID is AID.EarthenFistHit1 or AID.EarthenFistHit2 && _slams.Count > 0)
        {
            ++NumCasts;
            _slams.RemoveAt(0);
        }
    }
}

class EarthenFistOrder(BossModule module) : BossComponent(module)
{
    private Actor? _caster;
    private string _hint = "";

    public override void AddGlobalHints(GlobalHints hints)
    {
        if (_caster != null)
            hints.Add(_hint);
    }

    // sides as seen facing Titan Maximum (north): east = right
    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        var hint = (AID)spell.Action.ID switch
        {
            AID.EarthenFistLR => "Earthen Fist: right (east) half, then left (west) half",
            AID.EarthenFistRL => "Earthen Fist: left (west) half, then right (east) half",
            AID.EarthenFistLL => "Earthen Fist: right (east) half twice, stay west",
            AID.EarthenFistRR => "Earthen Fist: left (west) half twice, stay east",
            _ => null
        };
        if (hint != null)
        {
            _caster = caster;
            _hint = hint;
        }
    }

    public override void OnCastFinished(Actor caster, ActorCastInfo spell)
    {
        if (caster == _caster)
            _caster = null;
    }
}

// 18y away from the center (Knockback sheet row 107, seen in replays)
class DualEarthenFists(BossModule module) : Components.KnockbackFromCastTarget(module, AID.DualEarthenFistsKB, E04STitan.DualFistsDistance);
// the punch itself: 10y circle at the knockback origin (100,90), Action sheet EffectRange 10; replays show it hitting
// whenever the AI stood in the middle for the knockback
class DualEarthenFistsPunch(BossModule module) : Components.StandardAOEs(module, AID.DualEarthenFists, new AOEShapeCircle(E04STitan.DualFistsPunchRadius));

// Each punch removes a quadrant for good. Removed quadrants stay forbidden.
class PlateFracture(BossModule module) : Components.GenericAOEs(module, AID.PlateFractureAOE, "Quadrant is breaking!")
{
    private static readonly AOEShapeRect _shape = new(20, 10);
    private readonly List<AOEInstance> _pending = [];
    private readonly List<AOEInstance> _broken = [];

    public override IEnumerable<AOEInstance> ActiveAOEs(int slot, Actor actor) => _pending.Concat(_broken);

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action == WatchedAction)
            _pending.Add(new(_shape, caster.Position, spell.Rotation, Module.CastFinishAt(spell)));
        // the floor is rebuilt ~3s before Tumult (director update in replays); without this the AI keeps
        // treating three quadrants as holes and has nowhere safe for the second Earthen Fist
        else if ((AID)spell.Action.ID == AID.Tumult)
            _broken.Clear();
    }

    public override void OnCastFinished(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action == WatchedAction)
        {
            var i = _pending.FindIndex(a => (a.Origin - caster.Position).LengthSq() < 1);
            if (i >= 0)
            {
                _broken.Add(_pending[i] with { Activation = default });
                _pending.RemoveAt(i);
            }
        }
    }
}

class RockThrow(BossModule module) : Components.CastHint(module, AID.RockThrow, "Granite Gaol next: check Titan's HP");
// Keep Titan Maximum targeted: Living Shadow's area attacks clip the gaol (DRK.txt); targeting the gaol stops the shadow.
class GraniteGaol(BossModule module) : Components.AddsPointless(module, (uint)OID.GraniteGaol);
