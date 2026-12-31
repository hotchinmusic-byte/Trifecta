namespace Trifecta.Core.Data
{
    /// <summary>
    /// Four-tier progression used across tools, tech, units, weapons, and settlements.
    /// Level 1 starts at Bronze Age / salvage tech; Level 4 reaches futuristic / orbital tech.
    /// </summary>
    public enum TechTier
    {
        Tier1_BronzeSalvage = 1,
        Tier2_Industrial = 2,
        Tier3_ModernCorp = 3,
        Tier4_FuturisticOrbital = 4
    }

    public enum SettlementTier
    {
        Camp = 1,
        Settlement = 2,
        Corporation = 3,
        Superpower = 4
    }

    public enum SettlementDomain
    {
        Land,
        Underground,
        Sea,
        Undersea,
        FlyingFortress,
        RollingFortress,
        AircraftHoverCarrier,
        OrbitalFortress
    }

    public enum FactionId
    {
        NeutralDerelict,
        Player,
        AlliedSurvivors,
        RivalFaction,
        RogueAI,
        Nomad,
        TheLegion,
        LocustArmy
    }

    public enum NomadType
    {
        MerchantConvoy,
        MarauderCity,
        ScavengerFleet
    }

    public enum UnitClass
    {
        SettlerScavenger,
        ConstructionWorker,
        Architect,
        Engineer,
        Medic,
        Mercenary,
        Explorer,
        Diplomat,
        TravelingTradesman
    }

    public enum UnitBackground
    {
        None,
        SpyInformant,
        Merchant,
        Engineer,
        Diplomat,
        Explorer,
        Blacksmith
    }

    public enum StructureCategory
    {
        Shelter,
        DefenseWall,
        CoverBarrier,
        Factory,
        ResearchLab,
        ResourceNode,
        BunkerTunnelSeal,
        PortDock,
        OffshoreRig,
        OrbitalUplink,
        SupplyDepot
    }

    /// <summary>
    /// Destruction progression for buildings, cover, resource nodes, and bunker tunnel seals.
    /// </summary>
    public enum DamageState
    {
        Intact,
        Damaged,
        Critical,
        Breached,
        Rubble
    }

    public enum ResourceType
    {
        // Legacy / existing keys kept intact for serialization stability
        ScrapMetal,
        Fuel,
        Food,
        Alloy,
        Electronics,
        FirstWaveTech,
        Credits,

        // Full 9-resource Trifecta lore expansion (4 tiers each)
        WaterReserves,
        Minerals,
        OrganicMatter,
        EnergyGeneration,
        MechanicalParts,

        // Base proximity resupply provisions
        FoodRations,
        MedicalSupplies,
        Ammo
    }

    public enum DamageKind
    {
        Ballistic,
        Energy,
        Explosive,
        MiningDemolition,
        BunkerBuster
    }
}
