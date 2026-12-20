namespace BossMod.Shadowbringers.Raid.E04STitan;

// Solo Warrior plan, based on TITAN.txt.
// Solo assumptions: the player holds 100% of the aggro, every marker targets the player, and there are no tank swaps.
// Nothing here checks who Titan is targeting, and nothing uses Provoke or Shirk.
//
// Movement: this repo moves the player through AI hints (goal zones and forbidden zones) that the BossMod AI
// and its pathfinding (vnavmesh where enabled) follow. The "go to this coordinate" requests below are strong
// goal zones on a computed point. Forbidden zones from the mechanic components still take precedence, so a bad
// guess about a spot can never walk the player into a telegraphed AOE.

// Knockbacks that need an answer: Geocrush #1, Geocrush #2, Dual Earthen Fists #1, then any later Dual Earthen Fists.
// Odd count: Arm's Length in the second half of the cast.
// Even count: Arm's Length is still on cooldown (120s), so stack mitigation and move to a spot where the push is safe.
// The wheels push (Fault Zone) is not counted: TITAN.txt says to take it on purpose.
class SoloKnockbackPlan(BossModule module) : BossComponent(module)
{
    public int Count { get; private set; }
    private DateTime _resolve;
    private WPos _origin;
    private float _distance;

    public bool Pending => _resolve != default;
    public bool UseArmsLength => (Count & 1) == 1;

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.Geocrush:
                Begin(spell.LocXZ, E04STitan.GeocrushDistance, Module.CastFinishAt(spell));
                break;
            case AID.DualEarthenFists:
                Begin(caster.Position, E04STitan.DualFistsDistance, Module.CastFinishAt(spell, 0.7f));
                break;
            case AID.DualEarthenFistsKB:
                // the boss cast and the knockback cast start together: only refine the origin and timing
                _origin = spell.LocXZ;
                _resolve = Module.CastFinishAt(spell);
                break;
        }
    }

    private void Begin(WPos origin, float distance, DateTime resolve)
    {
        ++Count;
        _origin = origin;
        _distance = distance;
        _resolve = resolve;
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        if ((AID)spell.Action.ID is AID.Geocrush or AID.DualEarthenFistsKB)
            _resolve = default;
    }

    public override void Update()
    {
        if (Pending && WorldState.CurrentTime > _resolve.AddSeconds(2))
            _resolve = default;
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (!Pending)
            return;

        var remaining = (float)(_resolve - WorldState.CurrentTime).TotalSeconds;
        var immune = actor.FindStatus(WAR.SID.ArmsLength) != null || actor.FindStatus(WAR.SID.InnerStrength) != null;
        var armsLengthReady = SoloPlan.ReadyIn(WorldState, ClassShared.AID.ArmsLength) <= Math.Max(remaining - 0.5f, 0);

        if (UseArmsLength && armsLengthReady && !immune)
        {
            // second half of the cast; Arm's Length lasts 6s
            if (remaining <= 2.5f)
                hints.ActionsToExecute.Push(ActionID.MakeSpell(ClassShared.AID.ArmsLength), actor, ActionQueue.Priority.VeryHigh, remaining);
            return;
        }
        if (immune)
            return;

        // no immunity: stack mitigation, then stand close to the origin so the push goes toward the far corner
        if (actor.Class == Class.WAR)
        {
            SoloPlan.Use(hints, actor, WAR.AID.Reprisal, ActionQueue.Priority.High, remaining);
            SoloPlan.Use(hints, actor, WAR.AID.ThrillOfBattle, ActionQueue.Priority.High - 10, remaining);
            if (remaining <= 2)
                SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.High - 20, remaining);
        }

        var dest = KnockbackStandSpot();
        hints.GoalZones.Add(AIHints.GoalProximity(dest, 40, E04STitan.GoalWeight));
        hints.GoalZones.Add(AIHints.GoalSingleTarget(dest, 1.5f, E04STitan.GoalWeight));
    }

    // a spot near the origin, offset toward the corner farthest from it, so the full push stays inside the arena
    private WPos KnockbackStandSpot()
    {
        var c = Module.Center;
        var hw = E04STitan.ArenaHalfSize;
        WPos[] corners = [c + new WDir(-hw, -hw), c + new WDir(hw, -hw), c + new WDir(-hw, hw), c + new WDir(hw, hw)];
        var far = corners.MaxBy(p => (p - _origin).LengthSq());
        var dir = (far - _origin).Normalized();
        var room = (far - _origin).Length();
        // leave 3y of margin past the push
        var offset = Math.Clamp(room - _distance - 3, 0.5f, 3);
        return _origin + offset * dir;
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (Pending)
            hints.Add(UseArmsLength ? $"Knockback #{Count}: Arm's Length" : $"Knockback #{Count}: no Arm's Length, mitigate and aim the push at the far corner", false);
    }
}

// Wheels: stand beside the lane on the wide side. Gauntlets: stand in the lane in front, then step sideways after the slam.
class SoloFormPositioning(BossModule module) : BossComponent(module)
{
    private enum Form { None, Wheels, GauntletsFront, GauntletsSide }

    private Form _form;
    private DateTime _expire;
    private readonly FaultZoneKnockback? _push = module.FindComponent<FaultZoneKnockback>();

    private const float LaneHalfWidth = 5; // one 10y tile column; TODO verify
    private const float LandslideHalfWidth = 11; // 42 x 22 rect

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.EarthenWheels:
                Set(Form.Wheels, 10);
                break;
            case AID.FaultZoneAOE:
                if (_form == Form.Wheels)
                    Set(Form.None, 0);
                break;
            case AID.EarthenGauntlets:
                Set(Form.GauntletsFront, 10);
                break;
            case AID.MassiveLandslide:
                Set(Form.GauntletsSide, 5);
                break;
            case AID.MassiveLandslideAOE1:
            case AID.MassiveLandslideAOE2:
                if (_form == Form.GauntletsSide)
                    Set(Form.None, 0);
                break;
        }
    }

    private void Set(Form f, float duration)
    {
        _form = f;
        _expire = WorldState.FutureTime(duration);
    }

    public override void Update()
    {
        if (_form != Form.None && WorldState.CurrentTime > _expire)
            _form = Form.None;
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        var boss = Module.PrimaryActor;
        var fwd = boss.Rotation.ToDirection();
        var right = fwd.OrthoR();
        switch (_form)
        {
            case Form.Wheels:
                {
                    // the lane runs through Titan along his facing
                    var lanePoint = _push?.NearestOnLane(actor.Position) ?? boss.Position + fwd * fwd.Dot(actor.Position - boss.Position);
                    // the wide side (two tiles) is the side the arena center is on; tie-break on the player's side
                    var toCenter = right.Dot(Module.Center - boss.Position);
                    var side = Math.Abs(toCenter) > 1 ? MathF.Sign(toCenter) : (right.Dot(actor.Position - boss.Position) >= 0 ? 1 : -1);
                    var along = Math.Clamp(fwd.Dot(lanePoint - Module.Center), -15, 15);
                    var dest = Module.Center + fwd * along + right * (right.Dot(boss.Position - Module.Center) + side * (LaneHalfWidth + 1));
                    MoveTo(hints, dest);
                    // the lane itself: Titan drives through it
                    hints.AddForbiddenZone(ShapeDistance.Rect(boss.Position - 40 * fwd, boss.Position + 40 * fwd, LaneHalfWidth), _expire);
                    break;
                }
            case Form.GauntletsFront:
                MoveTo(hints, boss.Position + fwd * (boss.HitboxRadius + 3));
                break;
            case Form.GauntletsSide:
                {
                    var front = boss.Position + fwd * (boss.HitboxRadius + 3);
                    var side = right.Dot(actor.Position - boss.Position) >= 0 ? 1 : -1;
                    MoveTo(hints, front + right * (side * (LandslideHalfWidth + 3)));
                    hints.AddForbiddenZone(ShapeDistance.Rect(boss.Position, fwd, 42, 0, LandslideHalfWidth), WorldState.FutureTime(2));
                    break;
                }
        }
    }

    private static void MoveTo(AIHints hints, WPos dest)
    {
        hints.GoalZones.Add(AIHints.GoalProximity(dest, 40, E04STitan.GoalWeight));
        hints.GoalZones.Add(AIHints.GoalSingleTarget(dest, 1.5f, E04STitan.GoalWeight));
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        switch (_form)
        {
            case Form.Wheels:
                hints.Add("Wheels: stand BESIDE the lane on the wide side, take the push", false);
                break;
            case Form.GauntletsFront:
                hints.Add("Gauntlets: stand IN the lane in front of Titan", false);
                break;
            case Form.GauntletsSide:
                hints.Add("Gauntlets: step sideways out of the lane!", false);
                break;
        }
    }
}

// Crumbling Down: drop each rock at least two tiles away from the other one.
class SoloCrumblingDown(BossModule module) : BossComponent(module)
{
    private ulong _target;
    private DateTime _expire;

    public override void OnEventIcon(Actor actor, uint iconID, ulong targetID)
    {
        if (iconID == (uint)IconID.CrumblingDown)
        {
            _target = actor.InstanceID;
            _expire = WorldState.FutureTime(6);
        }
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (actor.InstanceID != _target || WorldState.CurrentTime > _expire)
            return;
        foreach (var rock in Module.Enemies(OID.MassiveBoulder).Where(r => !r.IsDestroyed))
            hints.AddForbiddenZone(ShapeDistance.Circle(rock.Position, 20), _expire);
    }
}

// Warrior cooldowns tied to specific hits.
class SoloWarriorMitigation(BossModule module) : BossComponent(module)
{
    private int _stonecrusherSets;
    private int _stonecrusherHits = -1; // -1: no set active
    private DateTime _stonecrusherCastEnd;
    private DateTime _stonecrusherWindowEnd;

    private DateTime _dualFistsMitEnd; // from the end of the Dual Earthen Fists cast to Earthen Anguish
    private DateTime _blueMarkerEnd;
    private DateTime _megalithEnd;
    private DateTime _raidwideEnd;
    private DateTime _orangeEnd;

    // Tectonic Uplift: let the first blue marker resolve, Holmgang shortly before the second set of markers
    // detonates, then Equilibrium.
    private bool _uplift; // inside Tectonic Uplift
    private int _upliftSets; // marker sets seen since Tectonic Uplift started
    private DateTime _lastUpliftIcon;
    private DateTime _secondSetEnd; // estimated detonation of the second set
    private DateTime _recoverEnd; // Equilibrium window after the second set

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.Stonecrusher:
                ++_stonecrusherSets;
                _stonecrusherHits = 0;
                _stonecrusherCastEnd = Module.CastFinishAt(spell);
                _stonecrusherWindowEnd = Module.CastFinishAt(spell, 8);
                break;
            case AID.DualEarthenFists:
                _dualFistsMitEnd = Module.CastFinishAt(spell, 6);
                break;
            case AID.Megalith:
                _megalithEnd = Module.CastFinishAt(spell);
                break;
            case AID.EarthenFury:
            case AID.EarthenFuryBleed:
            case AID.Tumult:
            case AID.VoiceOfTheLand:
                _raidwideEnd = Module.CastFinishAt(spell);
                break;
            case AID.TectonicUplift:
                _uplift = true;
                _upliftSets = 0;
                _lastUpliftIcon = default;
                _secondSetEnd = default;
                break;
        }
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.Stonecrusher:
                _stonecrusherHits = 1;
                break;
            case AID.StonecrusherFollowup:
                if (++_stonecrusherHits >= 3)
                    _stonecrusherHits = -1;
                break;
            case AID.EarthenAnguish:
                _dualFistsMitEnd = default;
                break;
            case AID.WeightOfTheWorldAOE:
            case AID.WeightOfTheWorldAOE2:
                _blueMarkerEnd = default;
                SecondSetDetonated();
                break;
            case AID.PulseOfTheLand:
            case AID.ForceOfTheLand:
                SecondSetDetonated();
                break;
            case AID.EarthenFury:
            case AID.EarthenFuryBleed:
                // the raidwide after the uplift markers closes the uplift window
                _uplift = false;
                break;
        }
    }

    public override void OnEventIcon(Actor actor, uint iconID, ulong targetID)
    {
        // solo: any marker is ours
        if (actor.Type != ActorType.Player)
            return;

        var icon = (IconID)iconID;
        switch (icon)
        {
            case IconID.WeightOfTheWorld:
                _blueMarkerEnd = WorldState.FutureTime(E04STitan.MarkerResolveDelay);
                break;
            case IconID.ForceOfTheLand:
                _orangeEnd = WorldState.FutureTime(E04STitan.MarkerResolveDelay);
                break;
        }

        if (_uplift && icon is IconID.WeightOfTheWorld or IconID.PulseOfTheLand or IconID.ForceOfTheLand)
        {
            // markers more than 2s apart start a new set; the second set is the one that needs Holmgang
            var now = WorldState.CurrentTime;
            if ((now - _lastUpliftIcon).TotalSeconds > 2 && ++_upliftSets == 2)
                _secondSetEnd = now.AddSeconds(E04STitan.MarkerResolveDelay);
            _lastUpliftIcon = now;
        }
    }

    private void SecondSetDetonated()
    {
        // ignore the first set's hits; only close the window once the second set is about to land
        if (_secondSetEnd == default || (_secondSetEnd - WorldState.CurrentTime).TotalSeconds > E04STitan.HolmgangLead)
            return;
        _secondSetEnd = default;
        _recoverEnd = WorldState.FutureTime(8);
    }

    public override void Update()
    {
        // fallback if the detonation event is missed
        if (_secondSetEnd != default && WorldState.CurrentTime > _secondSetEnd.AddSeconds(2))
        {
            _secondSetEnd = default;
            _recoverEnd = WorldState.FutureTime(6);
        }
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (actor.Class != Class.WAR)
            return;

        var now = WorldState.CurrentTime;
        float Left(DateTime t) => (float)(t - now).TotalSeconds;

        // Stonecrusher #1: take the first hit at full HP, then Holmgang for hits two and three, then Equilibrium
        if (_stonecrusherSets == 1 && now < _stonecrusherWindowEnd)
        {
            if (_stonecrusherHits is 1 or 2)
                SoloPlan.Use(hints, actor, WAR.AID.Holmgang, ActionQueue.Priority.VeryHigh, Left(_stonecrusherWindowEnd));
            else if (_stonecrusherHits < 0 && actor.HPMP.CurHP < actor.HPMP.MaxHP / 2)
                SoloPlan.Use(hints, actor, WAR.AID.Equilibrium, ActionQueue.Priority.High, 5);
        }

        // Stonecrusher #2: Damnation + Rampart during the cast, Bloodwhetting right before the first hit
        if (_stonecrusherSets == 2 && now < _stonecrusherWindowEnd && _stonecrusherHits is 0 or 1)
        {
            SoloPlan.Use(hints, actor, WAR.AID.Damnation, ActionQueue.Priority.High + 20, Left(_stonecrusherWindowEnd));
            SoloPlan.Use(hints, actor, WAR.AID.Rampart, ActionQueue.Priority.High + 10, Left(_stonecrusherWindowEnd));
            if (Left(_stonecrusherCastEnd) <= 1.5f)
                SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.High, Left(_stonecrusherWindowEnd));
        }

        // Dual Earthen Fists: Damnation, Rampart and Reprisal as the cast ends, before the blue marker and Earthen Anguish
        if (_dualFistsMitEnd != default && now < _dualFistsMitEnd && Left(_dualFistsMitEnd) <= 7)
        {
            SoloPlan.Use(hints, actor, WAR.AID.Damnation, ActionQueue.Priority.High + 20, Left(_dualFistsMitEnd));
            SoloPlan.Use(hints, actor, WAR.AID.Rampart, ActionQueue.Priority.High + 10, Left(_dualFistsMitEnd));
            SoloPlan.Use(hints, actor, WAR.AID.Reprisal, ActionQueue.Priority.High, Left(_dualFistsMitEnd));
        }

        // blue marker (Weight of the World): Bloodwhetting right before it hits
        if (_blueMarkerEnd != default && now < _blueMarkerEnd && Left(_blueMarkerEnd) <= 2.5f)
            SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.VeryHigh - 10, Left(_blueMarkerEnd));

        // second set of markers in Tectonic Uplift: Holmgang shortly before they detonate
        var secondSetPending = _secondSetEnd != default;
        if (secondSetPending && Left(_secondSetEnd) <= E04STitan.HolmgangLead)
            SoloPlan.Use(hints, actor, WAR.AID.Holmgang, ActionQueue.Priority.VeryHigh, Left(_secondSetEnd) + 1);

        // then recover with Equilibrium
        if (now < _recoverEnd)
            SoloPlan.Use(hints, actor, WAR.AID.Equilibrium, ActionQueue.Priority.High + 50, Left(_recoverEnd));

        // orange stack marker: Bloodwhetting (not for the second uplift set, Holmgang covers it)
        if (now < _orangeEnd && Left(_orangeEnd) <= 2.5f && !secondSetPending)
            SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.High, Left(_orangeEnd));

        // Megalith: shared physical buster, all of it on us
        if (now < _megalithEnd)
        {
            if (actor.HPMP.CurHP < actor.HPMP.MaxHP * 0.9f)
                SoloPlan.Use(hints, actor, WAR.AID.ThrillOfBattle, ActionQueue.Priority.High, Left(_megalithEnd));
            if (Left(_megalithEnd) <= 2)
                SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.High - 10, Left(_megalithEnd));
        }

        // raidwides: heal up with the short cooldowns, keep the long ones
        if (now < _raidwideEnd && Left(_raidwideEnd) <= 3)
        {
            SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.Medium + 500, Left(_raidwideEnd));
            if (actor.HPMP.CurHP < actor.HPMP.MaxHP * 0.7f)
                SoloPlan.Use(hints, actor, WAR.AID.Equilibrium, ActionQueue.Priority.High, Left(_raidwideEnd));
        }
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        var now = WorldState.CurrentTime;
        if (_stonecrusherSets == 1 && now < _stonecrusherWindowEnd && _stonecrusherHits >= 0)
            hints.Add("Stonecrusher #1: Holmgang after the first hit", false);
        if (_stonecrusherSets == 2 && now < _stonecrusherWindowEnd && _stonecrusherHits >= 0)
            hints.Add("Stonecrusher #2: Damnation + Rampart + Bloodwhetting", false);
        if (_blueMarkerEnd != default && now < _blueMarkerEnd)
            hints.Add("Blue marker: Bloodwhetting before it lands", false);
        if (_uplift && _upliftSets == 1 && _secondSetEnd == default)
            hints.Add("Tectonic Uplift: stay on the lower platform, let the first blue marker resolve", false);
        if (_secondSetEnd != default)
            hints.Add((_secondSetEnd - now).TotalSeconds <= E04STitan.HolmgangLead ? "Second markers: Holmgang now!" : "Second markers: Holmgang shortly before they detonate");
        if (now < _recoverEnd)
            hints.Add("Recover: Equilibrium", false);
    }
}

static class SoloPlan
{
    public static float ReadyIn<AID>(WorldState ws, AID aid) where AID : Enum
        => ActionDefinitions.Instance.Spell(aid)?.ReadyIn(ws.Client.Cooldowns, ws.Client.DutyActions) ?? float.MaxValue;

    public static void Use(AIHints hints, Actor actor, WAR.AID aid, float priority, float expireIn)
        => hints.ActionsToExecute.Push(ActionID.MakeSpell(aid), actor, priority, Math.Max(expireIn, 0.1f));
}
