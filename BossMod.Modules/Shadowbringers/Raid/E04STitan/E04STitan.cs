namespace BossMod.Shadowbringers.Raid.E04STitan;

class E04STitanStates : StateMachineBuilder
{
    public E04STitanStates(E04STitan module) : base(module)
    {
        // One phase for the whole fight: Titan goes untargetable at the transition and Titan Maximum takes over,
        // and the knockback counter has to carry over from Titan into the Titan Maximum part.
        SimplePhase(0, id => SimpleState(id, 10000, "Enrage"), "Titan + Titan Maximum")
            // generic mechanics
            .ActivateOnEnter<VoiceOfTheLand>()
            .ActivateOnEnter<EarthenFury>()
            .ActivateOnEnter<EarthenFuryBleed>()
            .ActivateOnEnter<Tumult>()
            .ActivateOnEnter<Stonecrusher>()
            .ActivateOnEnter<Megalith>()
            .ActivateOnEnter<WeightOfTheLand>()
            .ActivateOnEnter<EvilEarth>()
            .ActivateOnEnter<Explosion>()
            .ActivateOnEnter<CobaltExplosion>()
            .ActivateOnEnter<CrumblingDown>()
            .ActivateOnEnter<SeismicWave>()
            .ActivateOnEnter<Geocrush>()
            .ActivateOnEnter<Landslide>()
            .ActivateOnEnter<SideLandslide>()
            .ActivateOnEnter<FaultLine>()
            .ActivateOnEnter<FaultZoneKnockback>()
            .ActivateOnEnter<Magnitude50>()
            .ActivateOnEnter<TectonicUplift>()
            .ActivateOnEnter<EarthenFist>()
            .ActivateOnEnter<EarthenFistOrder>()
            .ActivateOnEnter<DualEarthenFists>()
            .ActivateOnEnter<DualEarthenFistsPunch>()
            .ActivateOnEnter<PlateFracture>()
            .ActivateOnEnter<RockThrow>()
            .ActivateOnEnter<GraniteGaol>()
            // solo plan (order matters: SoloFormPositioning reads FaultZoneKnockback, the job plans read SoloTimeline)
            .ActivateOnEnter<SoloKnockbackPlan>()
            .ActivateOnEnter<SoloFormPositioning>()
            .ActivateOnEnter<SoloCrumblingDown>()
            .ActivateOnEnter<SoloEarthenFist>()
            .ActivateOnEnter<SoloTimeline>()
            .ActivateOnEnter<SoloWarriorMitigation>()
            .ActivateOnEnter<SoloDarkKnightMitigation>()
            .ActivateOnEnter<SoloFirstGaol>()
            .Raw.Update = () => module.BossMaximum()?.IsDead == true;
    }
}

[ModuleInfo(GroupType = BossModuleInfo.GroupType.CFC, GroupID = 690, NameID = 8350)]
public class E04STitan(ModuleInit init) : BossModule(init, new(100, 100), new ArenaBoundsSquare(ArenaHalfSize))
{
    public const float ArenaHalfSize = 20;

    // Knockback sheet rows seen in replays: Fault Zone row 90 = 15y, Dual Earthen Fists row 107 = 18y away from source.
    // Geocrush is row 143 = 30y with a direction type (6) BossMod does not model; kept at the normal-mode 20 for now (Arm's Length covers it).
    public const float GeocrushDistance = 20;
    public const float FaultZoneDistance = 15;
    public const float DualFistsDistance = 18;
    public const float DualFistsPunchRadius = 10;

    // time from a marker icon to its hit; TITAN.txt gives ~6s for the Tectonic Uplift markers (5:24 -> 5:30)
    public const float MarkerResolveDelay = 6;

    // Holmgang for the second Tectonic Uplift marker set is pressed this many seconds before the estimated detonation;
    // it lasts 10s, so a little early is safe, late is not
    public const float HolmgangLead = 3;

    // weight of the "go to this spot" goal zones; high enough to beat staying in melee range
    public const float GoalWeight = 10;

    public Actor? BossMaximum() => Enemies(OID.BossMaximum).FirstOrDefault();

    protected override void CalculateModuleAIHints(int slot, Actor actor, PartyRolesConfig.Assignment assignment, AIHints hints)
    {
        // final phase: both Titans are up, attack the small one
        if (PrimaryActor.IsTargetable && BossMaximum() is { IsTargetable: true })
            hints.SetPriority(PrimaryActor, 1);
    }

    protected override void DrawEnemies(int pcSlot, Actor pc)
    {
        Arena.Actor(PrimaryActor, ArenaColor.Enemy);
        Arena.Actors(Enemies(OID.BossMaximum), ArenaColor.Enemy);
    }
}
