namespace BossMod.Shadowbringers.Raid.E04STitan;

// Solo plans for Warrior (TITAN.txt) and Dark Knight (DRK.txt). Each job's cooldowns only fire on that job;
// positioning applies to every job.
// Solo assumptions: the player holds 100% of the aggro, every marker targets the player, and there are no tank swaps.
// Nothing here checks who Titan is targeting, and nothing uses Provoke or Shirk.
//
// Movement: this repo moves the player through AI hints (goal zones and forbidden zones) that the BossMod AI
// and its pathfinding (vnavmesh where enabled) follow. The "go to this coordinate" requests below are strong
// goal zones on a computed point. Forbidden zones from the mechanic components still take precedence, so a bad
// guess about a spot can never walk the player into a telegraphed AOE.

// Knockbacks that need an answer: Geocrush #1, Geocrush #2, Dual Earthen Fists #1, then any later Dual Earthen Fists.
// Arm's Length in the second half of the cast on every one except #2 (Geocrush #2): it is still on cooldown there
// (120s), so stack mitigation and move to a spot where the push is safe. If Arm's Length isn't ready on any other one,
// the same fallback applies.
// The wheels push (Fault Zone) is not counted: TITAN.txt says to take it on purpose.
class SoloKnockbackPlan(BossModule module) : BossComponent(module)
{
    public int Count { get; private set; }
    private DateTime _resolve;
    private WPos _origin;
    private float _distance;
    private float _minOffset; // keep at least this far from the origin (Dual Earthen Fists punches it)

    public bool Pending => _resolve != default;
    public bool UseArmsLength => Count != 2;

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.Geocrush:
                Begin(spell.LocXZ, E04STitan.GeocrushDistance, Module.CastFinishAt(spell), 0);
                break;
            case AID.DualEarthenFists:
                Begin(spell.LocXZ, E04STitan.DualFistsDistance, Module.CastFinishAt(spell, 0.7f), E04STitan.DualFistsPunchRadius + 1.5f);
                break;
            case AID.DualEarthenFistsKB:
                // the boss cast and the knockback cast start together: only refine the origin and timing
                _origin = spell.LocXZ;
                _resolve = Module.CastFinishAt(spell);
                break;
        }
    }

    private void Begin(WPos origin, float distance, DateTime resolve, float minOffset)
    {
        ++Count;
        _origin = origin;
        _distance = distance;
        _minOffset = minOffset;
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
        else if (actor.Class == Class.DRK && remaining <= 2)
        {
            SoloPlan.Use(hints, actor, DRK.AID.Oblation, ActionQueue.Priority.High - 10, remaining);
            SoloPlan.UseBlackestNight(hints, actor, ActionQueue.Priority.High - 20, remaining);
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
        // leave 3y of margin past the push, but stay out of anything hitting the origin itself
        var offset = Math.Clamp(room - _distance - 3, Math.Max(0.5f, _minOffset), Math.Max(3, _minOffset));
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

// Fight events shared by the job plans: each window opens when a mechanic starts and closes when it lands.
// Solo: every marker is ours.
class SoloTimeline(BossModule module) : BossComponent(module)
{
    // Stonecrusher: three hits, the first one cast
    public int StonecrusherSets { get; private set; }
    public int StonecrusherHits { get; private set; } = -1; // -1: no set active
    public DateTime StonecrusherCastEnd { get; private set; }
    public DateTime StonecrusherWindowEnd { get; private set; }
    public bool StonecrusherActive => WorldState.CurrentTime < StonecrusherWindowEnd && StonecrusherHits >= 0;

    // Dual Earthen Fists: from the cast start to Earthen Anguish (the untelegraphed buster after the blue marker)
    public int DualFistsCasts { get; private set; }
    public DateTime DualFistsEnd { get; private set; }

    public DateTime MegalithEnd { get; private set; }
    public DateTime RaidwideEnd { get; private set; }

    // marker sets: icons less than 2s apart belong to the same set
    public DateTime SetEnd { get; private set; } // estimated detonation of the current set, default if none
    public bool SetBlue { get; private set; }
    public bool SetYellow { get; private set; }
    public bool SetOrange { get; private set; }
    public bool SetTriple => SetBlue && SetYellow && SetOrange;
    private DateTime _lastIcon;

    // Tectonic Uplift: the second set of the FIRST uplift is the big one (Holmgang / Living Dead)
    public int UpliftCount { get; private set; }
    private bool _inUplift;
    private int _upliftSets;
    public bool SetIsBigUpliftSet { get; private set; }
    public DateTime RecoverEnd { get; private set; } // after the big set detonates

    // first Granite Gaol
    public bool TitanLeft { get; private set; } // from Titan leaving until the first Plate Fracture
    public int RockThrows { get; private set; }
    public bool FirstGaolDone { get; private set; }

    public float Left(DateTime t) => (float)(t - WorldState.CurrentTime).TotalSeconds;
    public bool Pending(DateTime t) => t != default && WorldState.CurrentTime < t;

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.Stonecrusher:
                ++StonecrusherSets;
                StonecrusherHits = 0;
                StonecrusherCastEnd = Module.CastFinishAt(spell);
                StonecrusherWindowEnd = Module.CastFinishAt(spell, 8);
                break;
            case AID.DualEarthenFists:
                ++DualFistsCasts;
                DualFistsEnd = Module.CastFinishAt(spell, 6);
                break;
            case AID.Megalith:
                MegalithEnd = Module.CastFinishAt(spell);
                break;
            case AID.EarthenFury:
            case AID.EarthenFuryBleed:
            case AID.Tumult:
            case AID.VoiceOfTheLand:
                RaidwideEnd = Module.CastFinishAt(spell);
                break;
            case AID.TectonicUplift:
                ++UpliftCount;
                _inUplift = true;
                _upliftSets = 0;
                break;
            case AID.RockThrow:
                ++RockThrows;
                break;
            case AID.PlateFractureFR:
            case AID.PlateFractureBR:
            case AID.PlateFractureBL:
            case AID.PlateFractureFL:
                TitanLeft = false;
                break;
        }
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        switch ((AID)spell.Action.ID)
        {
            case AID.Stonecrusher:
                StonecrusherHits = 1;
                break;
            case AID.StonecrusherFollowup:
                if (++StonecrusherHits >= 3)
                    StonecrusherHits = -1;
                break;
            case AID.EarthenAnguish:
                DualFistsEnd = default;
                break;
            case AID.WeightOfTheWorldAOE:
            case AID.WeightOfTheWorldAOE2:
            case AID.PulseOfTheLand:
            case AID.ForceOfTheLand:
                SetDetonated();
                break;
            case AID.EarthenFury:
            case AID.EarthenFuryBleed:
                _inUplift = false;
                if (RockThrows >= 1 && !TitanLeft)
                    FirstGaolDone = true; // the arena repair after the first three Plate Fractures
                break;
            case AID.Orogenesis:
                if (RockThrows == 0)
                    TitanLeft = true;
                break;
        }
    }

    public override void OnEventIcon(Actor actor, uint iconID, ulong targetID)
    {
        if (actor.Type != ActorType.Player)
            return;
        var icon = (IconID)iconID;
        if (icon is not (IconID.WeightOfTheWorld or IconID.PulseOfTheLand or IconID.ForceOfTheLand))
            return;

        var now = WorldState.CurrentTime;
        if ((now - _lastIcon).TotalSeconds > 2)
        {
            // new set
            SetEnd = now.AddSeconds(E04STitan.MarkerResolveDelay);
            SetBlue = SetYellow = SetOrange = false;
            SetIsBigUpliftSet = _inUplift && ++_upliftSets == 2 && UpliftCount == 1;
        }
        _lastIcon = now;
        switch (icon)
        {
            case IconID.WeightOfTheWorld:
                SetBlue = true;
                break;
            case IconID.PulseOfTheLand:
                SetYellow = true;
                break;
            case IconID.ForceOfTheLand:
                SetOrange = true;
                break;
        }
    }

    private void SetDetonated()
    {
        // ignore hits that are not the current set landing (e.g. an earlier set still resolving)
        if (SetEnd == default || Left(SetEnd) > E04STitan.HolmgangLead)
            return;
        CloseSet(8);
    }

    private void CloseSet(float recover)
    {
        if (SetIsBigUpliftSet)
            RecoverEnd = WorldState.FutureTime(recover);
        SetEnd = default;
        SetIsBigUpliftSet = false;
    }

    public override void Update()
    {
        // fallback if the detonation event is missed
        if (SetEnd != default && WorldState.CurrentTime > SetEnd.AddSeconds(2))
            CloseSet(6);
    }
}

// Warrior cooldowns tied to specific hits (TITAN.txt).
class SoloWarriorMitigation(BossModule module) : BossComponent(module)
{
    private readonly SoloTimeline _t = module.FindComponent<SoloTimeline>()!;

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (actor.Class != Class.WAR)
            return;
        var t = _t;
        var now = WorldState.CurrentTime;

        // Stonecrusher #1: take the first hit at full HP, then Holmgang for hits two and three, then Equilibrium
        if (t.StonecrusherSets == 1 && now < t.StonecrusherWindowEnd)
        {
            if (t.StonecrusherHits is 1 or 2)
                SoloPlan.Use(hints, actor, WAR.AID.Holmgang, ActionQueue.Priority.VeryHigh, t.Left(t.StonecrusherWindowEnd));
            else if (t.StonecrusherHits < 0 && actor.HPMP.CurHP < actor.HPMP.MaxHP / 2)
                SoloPlan.Use(hints, actor, WAR.AID.Equilibrium, ActionQueue.Priority.High, 5);
        }

        // Stonecrusher #2: Damnation + Rampart during the cast, Bloodwhetting right before the first hit
        if (t.StonecrusherSets == 2 && now < t.StonecrusherWindowEnd && t.StonecrusherHits is 0 or 1)
        {
            SoloPlan.Use(hints, actor, WAR.AID.Damnation, ActionQueue.Priority.High + 20, t.Left(t.StonecrusherWindowEnd));
            SoloPlan.Use(hints, actor, WAR.AID.Rampart, ActionQueue.Priority.High + 10, t.Left(t.StonecrusherWindowEnd));
            if (t.Left(t.StonecrusherCastEnd) <= 1.5f)
                SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.High, t.Left(t.StonecrusherWindowEnd));
        }

        // Dual Earthen Fists: Damnation, Rampart and Reprisal as the cast ends, before the blue marker and Earthen Anguish
        if (t.Pending(t.DualFistsEnd) && t.Left(t.DualFistsEnd) <= 7)
        {
            SoloPlan.Use(hints, actor, WAR.AID.Damnation, ActionQueue.Priority.High + 20, t.Left(t.DualFistsEnd));
            SoloPlan.Use(hints, actor, WAR.AID.Rampart, ActionQueue.Priority.High + 10, t.Left(t.DualFistsEnd));
            SoloPlan.Use(hints, actor, WAR.AID.Reprisal, ActionQueue.Priority.High, t.Left(t.DualFistsEnd));
        }

        if (t.Pending(t.SetEnd))
        {
            var left = t.Left(t.SetEnd);
            if (t.SetIsBigUpliftSet)
            {
                // second set of markers in the first Tectonic Uplift: Holmgang shortly before they detonate
                if (left <= E04STitan.HolmgangLead)
                    SoloPlan.Use(hints, actor, WAR.AID.Holmgang, ActionQueue.Priority.VeryHigh, left + 1);
            }
            else if (left <= 2.5f && (t.SetBlue || t.SetOrange))
            {
                // blue (Weight of the World) or orange (stack): Bloodwhetting right before it lands
                SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, t.SetBlue ? ActionQueue.Priority.VeryHigh - 10 : ActionQueue.Priority.High, left);
            }
        }

        // after the big uplift set: recover with Equilibrium
        if (now < t.RecoverEnd)
            SoloPlan.Use(hints, actor, WAR.AID.Equilibrium, ActionQueue.Priority.High + 50, t.Left(t.RecoverEnd));

        // Megalith: shared physical buster, all of it on us
        if (now < t.MegalithEnd)
        {
            if (actor.HPMP.CurHP < actor.HPMP.MaxHP * 0.9f)
                SoloPlan.Use(hints, actor, WAR.AID.ThrillOfBattle, ActionQueue.Priority.High, t.Left(t.MegalithEnd));
            if (t.Left(t.MegalithEnd) <= 2)
                SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.High - 10, t.Left(t.MegalithEnd));
        }

        // raidwides: heal up with the short cooldowns, keep the long ones
        if (now < t.RaidwideEnd && t.Left(t.RaidwideEnd) <= 3)
        {
            SoloPlan.Use(hints, actor, WAR.AID.Bloodwhetting, ActionQueue.Priority.Medium + 500, t.Left(t.RaidwideEnd));
            if (actor.HPMP.CurHP < actor.HPMP.MaxHP * 0.7f)
                SoloPlan.Use(hints, actor, WAR.AID.Equilibrium, ActionQueue.Priority.High, t.Left(t.RaidwideEnd));
        }
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (actor.Class != Class.WAR)
            return;
        var t = _t;
        if (t.StonecrusherSets == 1 && t.StonecrusherActive)
            hints.Add("Stonecrusher #1: Holmgang after the first hit", false);
        if (t.StonecrusherSets == 2 && t.StonecrusherActive)
            hints.Add("Stonecrusher #2: Damnation + Rampart + Bloodwhetting", false);
        SoloPlan.UpliftHints(t, hints, "Holmgang", "Equilibrium");
    }
}

// Dark Knight cooldowns tied to specific hits (DRK.txt). Living Dead is saved for the big Tectonic Uplift set,
// Living Shadow and Salted Earth for the first Granite Gaol (see SoloFirstGaol).
class SoloDarkKnightMitigation(BossModule module) : BossComponent(module)
{
    private readonly SoloTimeline _t = module.FindComponent<SoloTimeline>()!;

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        if (actor.Class != Class.DRK)
            return;
        var t = _t;
        var now = WorldState.CurrentTime;
        const float P = ActionQueue.Priority.High;

        // Stonecrusher: Rampart (+ Reprisal) during the cast, shields near the first impact. #2 keeps Shadowed Vigil for 4:56.
        if (t.StonecrusherActive && t.StonecrusherHits is 0 or 1)
        {
            var window = t.Left(t.StonecrusherWindowEnd);
            SoloPlan.Use(hints, actor, DRK.AID.Rampart, P + 20, window);
            if (t.StonecrusherSets <= 2)
                SoloPlan.Use(hints, actor, DRK.AID.Reprisal, P + 10, window);
            if (t.Left(t.StonecrusherCastEnd) <= 1.5f)
            {
                if (t.StonecrusherSets != 2)
                    SoloPlan.Use(hints, actor, DRK.AID.ShadowedVigil, P + 5, window);
                SoloPlan.Use(hints, actor, DRK.AID.Oblation, P, window);
                SoloPlan.UseBlackestNight(hints, actor, P - 5, window);
            }
        }

        // Dual Earthen Fists: Rampart, Reprisal and Shadowed Vigil for the blue marker + Earthen Anguish;
        // after the first gaol, Living Dead for the buster (Arm's Length is handled by SoloKnockbackPlan)
        if (t.Pending(t.DualFistsEnd))
        {
            var window = t.Left(t.DualFistsEnd);
            SoloPlan.Use(hints, actor, DRK.AID.Rampart, P + 20, window);
            SoloPlan.Use(hints, actor, DRK.AID.Reprisal, P + 10, window);
            SoloPlan.Use(hints, actor, DRK.AID.ShadowedVigil, P + 5, window);
            // from the end of the cast: Living Dead lasts 10s, enough for the blue marker and the buster
            if (t.FirstGaolDone && window <= 6)
                SoloPlan.Use(hints, actor, DRK.AID.LivingDead, ActionQueue.Priority.VeryHigh, window);
        }

        if (t.Pending(t.SetEnd))
        {
            var left = t.Left(t.SetEnd);
            if (t.SetIsBigUpliftSet)
            {
                // first Tectonic Uplift, second set: Living Dead a few seconds before it detonates
                if (left <= E04STitan.HolmgangLead)
                    SoloPlan.Use(hints, actor, DRK.AID.LivingDead, ActionQueue.Priority.VeryHigh, left + 1);
            }
            else
            {
                // blue + orange overlap: Reprisal and Dark Missionary shortly before
                if (t.SetBlue && t.SetOrange && left <= 4)
                {
                    SoloPlan.Use(hints, actor, DRK.AID.Reprisal, P + 10, left);
                    SoloPlan.Use(hints, actor, DRK.AID.DarkMissionary, P + 5, left);
                }
                // triple markers: Shadowed Vigil too
                if (t.SetTriple && left <= 3)
                    SoloPlan.Use(hints, actor, DRK.AID.ShadowedVigil, P + 15, left);
                // any blue (magic vulnerability) or orange: Dark Mind, Oblation and TBN late
                if ((t.SetBlue || t.SetOrange) && left <= 2.5f)
                {
                    if (t.SetBlue)
                    {
                        SoloPlan.Use(hints, actor, DRK.AID.DarkMind, P, left);
                        SoloPlan.Use(hints, actor, DRK.AID.Oblation, P - 5, left);
                    }
                    SoloPlan.UseBlackestNight(hints, actor, t.SetBlue ? ActionQueue.Priority.VeryHigh - 10 : P - 10, left);
                }
            }
        }

        // Megalith: late Rampart so it also covers the markers after it, then a fresh TBN
        if (now < t.MegalithEnd)
        {
            var left = t.Left(t.MegalithEnd);
            if (left <= 3)
                SoloPlan.Use(hints, actor, DRK.AID.Rampart, P, left + 1);
            if (left <= 2)
                SoloPlan.UseBlackestNight(hints, actor, P - 5, left);
        }

        // raidwides: TBN when MP allows, keeping a reserve for the next marker
        if (now < t.RaidwideEnd && t.Left(t.RaidwideEnd) <= 2 && actor.HPMP.CurMP >= 6000)
            SoloPlan.UseBlackestNight(hints, actor, ActionQueue.Priority.Medium + 500, t.Left(t.RaidwideEnd));
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (actor.Class != Class.DRK)
            return;
        var t = _t;
        if (t.StonecrusherActive)
            hints.Add($"Stonecrusher #{t.StonecrusherSets}: Rampart{(t.StonecrusherSets <= 2 ? " + Reprisal" : "")}, Oblation + TBN on the first hit", false);
        SoloPlan.UpliftHints(t, hints, "Living Dead", "keep attacking to clear Walking Dead");
    }
}

// First Granite Gaol + Plate Fracture: positioning for every job, Living Shadow and Salted Earth for DRK.
// Boss modules can't stop the rotation from spending Living Shadow or Salted Earth, so the hold from Titan leaving
// (~3:45) to the first Plate Fracture (~5:56) is shown as a hint; set those rotation tracks to hold if needed.
class SoloFirstGaol(BossModule module) : BossComponent(module)
{
    private readonly SoloTimeline _t = module.FindComponent<SoloTimeline>()!;
    private DateTime _plateEnd; // first Plate Fracture cast after the first Rock Throw
    private int _side; // +1: stand right of the center line (facing Titan Maximum), -1: left
    private bool _done;

    private const float FrontOffset = 4; // toward Titan Maximum
    private const float SideOffset = 3; // just across the center line

    // from replays (DRK and WAR pulls 2026-12-20): the player is entombed 10.1s after the Rock Throw cast ends,
    // which is 132.3s after Orogenesis; the first Plate Fracture cast starts 3.2s after Rock Throw
    private const float GaolAfterRockThrow = 10.1f;
    private const float GaolAfterOrogenesis = 132.3f;
    // when the holds are lifted, relative to the entombment: Living Shadow around the Plate Fracture cast start,
    // Salted Earth once we are standing on the gaol spot
    private const uint MpSpendThreshold = 9000;
    private const float ShadowLead = 7.5f;
    private const float SaltLead = 4;
    private const float ShadowCooldown = 120;
    private const float SaltCooldown = 90;

    private DateTime _orogenesisAt;
    private DateTime _rockThrowAt;

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        if ((AID)spell.Action.ID == AID.Orogenesis && _orogenesisAt == default)
            _orogenesisAt = WorldState.CurrentTime;
        else if ((AID)spell.Action.ID == AID.RockThrow && _rockThrowAt == default)
            _rockThrowAt = WorldState.CurrentTime;
    }

    // estimated moment of the first entombment, once Titan has left
    private DateTime GaolAt => _rockThrowAt != default ? _rockThrowAt.AddSeconds(GaolAfterRockThrow)
        : _orogenesisAt != default ? _orogenesisAt.AddSeconds(GaolAfterOrogenesis) : default;

    // hold the action if using it now would leave it on cooldown when we need it (release = gaol - lead)
    private float HoldLeft(float lead, float cooldown)
    {
        if (GaolAt == default)
            return 0;
        var toRelease = (float)(GaolAt.AddSeconds(-lead) - WorldState.CurrentTime).TotalSeconds;
        return toRelease > 0 && toRelease < cooldown + 1 ? toRelease : 0;
    }

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (_done || _t.RockThrows != 1)
            return;
        // the quadrant named by the cast is the one breaking first; start in the front quadrant on the other side
        _side = (AID)spell.Action.ID switch
        {
            AID.PlateFractureFR or AID.PlateFractureBR => -1,
            AID.PlateFractureFL or AID.PlateFractureBL => +1,
            _ => 0
        };
        if (_side != 0)
        {
            _plateEnd = Module.CastFinishAt(spell);
            _done = true;
        }
    }

    private bool Active => _plateEnd != default && WorldState.CurrentTime < _plateEnd.AddSeconds(1);

    private WPos? Spot()
    {
        var maximum = ((E04STitan)Module).BossMaximum();
        if (maximum == null)
            return null;
        var fwd = (maximum.Position - Module.Center).Normalized();
        var right = fwd.OrthoR(); // facing Titan Maximum (north), this is screen right (east)
        return Module.Center + fwd * FrontOffset + right * (_side * SideOffset);
    }

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        // RotationSolver and the like spend Living Shadow/Salted Earth on cooldown, which leaves them a couple of seconds short for the gaol;
        // forbidden actions are refused by the UseAction hook, whoever presses them
        if (actor.Class == Class.DRK)
        {
            if (HoldLeft(ShadowLead, ShadowCooldown) > 0)
            {
                hints.ForbiddenActions.Add(ActionID.MakeSpell(DRK.AID.LivingShadow));
                // RotationSolver pools MP for Edge of Shadow alongside Living Shadow; while we hold the shadow, spend near-capped MP
                // instead of wasting regen, still leaving 6,000 for The Blackest Night
                if (actor.HPMP.CurMP >= MpSpendThreshold && WorldState.Actors.Find(actor.TargetID) is Actor target && target.Type == ActorType.Enemy && !target.IsAlly)
                    hints.ActionsToExecute.Push(ActionID.MakeSpell(DRK.AID.EdgeOfShadow), target, ActionQueue.Priority.Low);
            }
            if (HoldLeft(SaltLead, SaltCooldown) > 0)
                hints.ForbiddenActions.Add(ActionID.MakeSpell(DRK.AID.SaltedEarth));
        }

        if (!Active || Spot() is not WPos spot)
            return;
        hints.GoalZones.Add(AIHints.GoalProximity(spot, 40, E04STitan.GoalWeight));
        hints.GoalZones.Add(AIHints.GoalSingleTarget(spot, 1, E04STitan.GoalWeight));

        if (actor.Class != Class.DRK)
            return;
        var left = (float)(_plateEnd - WorldState.CurrentTime).TotalSeconds;
        // Living Shadow as soon as the cast starts, Salted Earth at the spot where the gaol will lock us
        SoloPlan.UseDRK(hints, actor, DRK.AID.LivingShadow, ActionQueue.Priority.VeryHigh, left);
        var shadowOut = SoloPlan.ReadyIn(WorldState, DRK.AID.LivingShadow) > 30;
        if (shadowOut && HoldLeft(SaltLead, SaltCooldown) <= 0 && ((actor.Position - spot).LengthSq() <= 4 || left <= 3))
            SoloPlan.UseDRK(hints, actor, DRK.AID.SaltedEarth, ActionQueue.Priority.VeryHigh - 10, left);
    }

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        if (actor.Class == Class.DRK)
        {
            var ls = HoldLeft(ShadowLead, ShadowCooldown);
            var se = HoldLeft(SaltLead, SaltCooldown);
            if (ls > 0 || se > 0)
                hints.Add($"Holding for the gaol: Living Shadow {(ls > 0 ? $"{ls:f0}s" : "free")}, Salted Earth {(se > 0 ? $"{se:f0}s" : "free")}", false);
        }
        if (actor.Class == Class.DRK && _t.RockThrows == 1 && !_done)
        {
            var ls = SoloPlan.ReadyIn(WorldState, DRK.AID.LivingShadow);
            var se = SoloPlan.ReadyIn(WorldState, DRK.AID.SaltedEarth);
            if (ls > 8 || se > 10)
                hints.Add($"Gaol check: Living Shadow ready in {ls:f0}s, Salted Earth in {se:f0}s, the gaol will likely hold!");
        }
        // manual step (RotationSolver's targeting can't be changed from here): its Auto (Big) mode keeps Titan Maximum targeted,
        // Manual lets the shadow and Salted Earth work on the gaol; Living Dead for the Tectonic Uplift markers ends ~25s before
        if (actor.Class == Class.DRK && GaolAt != default)
        {
            var toGaol = (float)(GaolAt - WorldState.CurrentTime).TotalSeconds;
            if (toGaol is > 0 and < 24)
                hints.Add($"Gaol in {toGaol:f0}s: switch RotationSolver targeting to MANUAL");
            else if (toGaol is <= 0 and > -30 && actor.IsTargetable)
                hints.Add("Out of the gaol: switch RotationSolver targeting back to AUTO", false);
        }
        if (Active)
            hints.Add(_side > 0 ? "First gaol: front-RIGHT near the center line, keep Titan Maximum targeted" : "First gaol: front-LEFT near the center line, keep Titan Maximum targeted", false);
        else if (actor.Class == Class.WAR && _t.RockThrows == 1 && !_done)
            hints.Add("Granite Gaol: Warrior has no verified way out, check Titan's HP");
    }
}

// Earthen Fist + Weight of the Land: the tiles start their 4.7s cast as the first slam lands and go off 0.6s after the second,
// so reacting slam by slam leaves ~3s to cross the arena and find a clear tile. Instead: wait beside the center line on the
// side the next slam misses, on a row whose tile on the final side (the half the last slam misses) is clear, and step over.
class SoloEarthenFist(BossModule module) : BossComponent(module)
{
    private readonly EarthenFist _fist = module.FindComponent<EarthenFist>()!;
    private readonly WeightOfTheLand _weight = module.FindComponent<WeightOfTheLand>()!;
    private readonly EvilEarth _evil = module.FindComponent<EvilEarth>()!; // the second Earthen Fist comes with Evil Earth tiles

    private const float MidlineOffset = 1.5f;
    private const float TileSize = 10;

    private IEnumerable<Actor> TileCasters => _weight.Casters.Concat(_evil.Casters);
    private bool TileFree(float x, float zStart) => !TileCasters.Any(c => MathF.Abs(c.Position.X - x) < 1 && MathF.Abs(c.Position.Z - zStart) < 1);

    public override void AddAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        var slams = _fist.Slams;
        if (slams.Count == 0)
            return;

        var cx = Module.Center.X;
        var waitSign = slams[0].Origin.X > cx ? -1 : 1; // +1 = east half
        var finalSign = slams[^1].Origin.X > cx ? -1 : 1;
        var finalTileX = cx + finalSign * TileSize / 2;
        var waitTileX = cx + waitSign * TileSize / 2;

        // tile rows start at z = 80, 90, 100, 110; before the tiles are known, wait at the middle (reaches any row in time)
        var z = Module.Center.Z;
        if (TileCasters.Any())
        {
            var top = Module.Center.Z - E04STitan.ArenaHalfSize;
            var rows = Enumerable.Range(0, 4).Select(i => top + i * TileSize);
            var good = rows.Where(r => TileFree(finalTileX, r)).ToList();
            var best = good.Where(r => TileFree(waitTileX, r)).DefaultIfEmpty(float.NaN).MinBy(r => MathF.Abs(r + TileSize / 2 - actor.Position.Z));
            if (float.IsNaN(best) && good.Count > 0)
                best = good.MinBy(r => MathF.Abs(r + TileSize / 2 - actor.Position.Z));
            if (!float.IsNaN(best))
                z = best + TileSize / 2;
        }

        var dest = waitSign == finalSign ? new WPos(finalTileX, z) : new WPos(cx + waitSign * MidlineOffset, z);
        hints.GoalZones.Add(AIHints.GoalProximity(dest, 40, E04STitan.GoalWeight));
        hints.GoalZones.Add(AIHints.GoalSingleTarget(dest, 1, E04STitan.GoalWeight));
    }
}

static class SoloPlan
{
    public static float ReadyIn<AID>(WorldState ws, AID aid) where AID : Enum
        => ActionDefinitions.Instance.Spell(aid)?.ReadyIn(ws.Client.Cooldowns, ws.Client.DutyActions) ?? float.MaxValue;

    public static void Use(AIHints hints, Actor actor, WAR.AID aid, float priority, float expireIn)
        => hints.ActionsToExecute.Push(ActionID.MakeSpell(aid), actor, priority, Math.Max(expireIn, 0.1f));

    public static void Use(AIHints hints, Actor actor, DRK.AID aid, float priority, float expireIn) => UseDRK(hints, actor, aid, priority, expireIn);

    public static void UseDRK(AIHints hints, Actor actor, DRK.AID aid, float priority, float expireIn)
        => hints.ActionsToExecute.Push(ActionID.MakeSpell(aid), actor, priority, Math.Max(expireIn, 0.1f));

    // The Blackest Night: 3,000 MP, don't refresh an unbroken shield
    public static void UseBlackestNight(AIHints hints, Actor actor, float priority, float expireIn)
    {
        if (actor.HPMP.CurMP >= 3000 && actor.FindStatus(DRK.SID.TheBlackestNight) == null)
            UseDRK(hints, actor, DRK.AID.TheBlackestNight, priority, expireIn);
    }

    public static void UpliftHints(SoloTimeline t, BossComponent.TextHints hints, string save, string recover)
    {
        if (t.UpliftCount == 1 && t.Pending(t.SetEnd) && t.SetIsBigUpliftSet)
            hints.Add(t.Left(t.SetEnd) <= E04STitan.HolmgangLead ? $"Second markers: {save} now!" : $"Second markers: {save} shortly before they detonate");
        else if (t.UpliftCount == 1 && t.Pending(t.SetEnd) && t.SetBlue && !t.SetIsBigUpliftSet)
            hints.Add("Tectonic Uplift: stay on the lower platform, let the first blue marker resolve", false);
        if (t.Pending(t.RecoverEnd))
            hints.Add($"Recover: {recover}", false);
    }
}
