
using System;
using System.Collections.Generic;
using System.Linq;

internal static class VABOrganizerHelper
{
    private const string NodeName = "VABORGANIZER";

    private const string ConditionalNodeName =
        "VABORGANIZER:NEEDS[VABOrganizer]";

    private static HashSet<string> standardSubcategories;

    private static Dictionary<string, string> stockSubcategories;

    #region Initialization

    /// <summary>
    /// Loads and caches the standard VABOrganizer subcategories
    /// and stock part subcategory assignments.
    ///
    /// Call after ModuleManager has finished processing configs.
    /// </summary>
    private static void InitializeSubcategories()
    {
        if (standardSubcategories != null)
            return;

        standardSubcategories = new HashSet<string>(
            StringComparer.Ordinal);

        stockSubcategories = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);

        // Load standard VABOrganizer subcategories.
        foreach (var entry in GameDatabase.Instance
            .GetConfigs("ORGANIZERSUBCATEGORY"))
        {
            // Exclude custom subcategories from other mods.
            if (!entry.url.StartsWith(
                "VABOrganizer/",
                StringComparison.OrdinalIgnoreCase))
                continue;

            string name = entry.config.GetValue("name");

            if (!string.IsNullOrEmpty(name))
                standardSubcategories.Add(name);
        }

        // Cache the stock part subcategory assignments.
        foreach (var entry in GameDatabase.Instance
            .GetConfigs("PART"))
        {
            if (!entry.url.StartsWith(
                    "Squad/",
                    StringComparison.OrdinalIgnoreCase) &&
                !entry.url.StartsWith(
                    "SquadExpansion/",
                    StringComparison.OrdinalIgnoreCase))
                continue;

            ConfigNode organizer =
                entry.config.GetNode(NodeName);

            if (organizer == null)
                continue;

            string name = entry.config.GetValue("name");

            string subcategory =
                organizer.GetValue("organizerSubcategory");

            if (string.IsNullOrEmpty(name) ||
                string.IsNullOrEmpty(subcategory))
                continue;

            if (!standardSubcategories.Contains(subcategory))
                continue;

            stockSubcategories[NormalizePartName(name)] =
                subcategory;
        }
    }

    private static string NormalizePartName(string name)
    {
        return name.Replace('.', '_');
    }

    /// <summary>
    /// Clears the cached database information.
    /// </summary>
    internal static void ClearCache()
    {
        standardSubcategories = null;
        stockSubcategories = null;
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// Adds or updates the VABOrganizer node in a part config.
    ///
    /// Returns the assigned subcategory, or null if no suitable
    /// subcategory could be determined.
    /// </summary>
    internal static string AddVABOrganizer(
        ConfigNode partConfig,
        bool conditional = true,
        string overrideSubcategory = null)
    {
        partConfig = GetPartNode(partConfig);

        if (partConfig == null)
            return null;

        InitializeSubcategories();

        string subcategory;

        if (!string.IsNullOrEmpty(overrideSubcategory))
        {
            if (!IsValidSubcategory(overrideSubcategory))
                return null;

            subcategory = overrideSubcategory;
        }
        else
        {
            subcategory = DetermineSubcategory(partConfig);
        }

        if (string.IsNullOrEmpty(subcategory))
            return null;

        if (!IsValidSubcategory(subcategory))
            return null;

        // Reuse an existing node when possible.
        ConfigNode organizer =
            partConfig.GetNode(NodeName) ??
            partConfig.GetNode(ConditionalNodeName) ??
            new ConfigNode(NodeName);

        // Remove existing nodes to prevent duplicates.
        partConfig.RemoveNodes(NodeName);
        partConfig.RemoveNodes(ConditionalNodeName);

        organizer.name = conditional
            ? ConditionalNodeName
            : NodeName;

        organizer.SetValue(
            "organizerSubcategory",
            subcategory,
            true);

        partConfig.AddNode(organizer);

        return subcategory;
    }

    /// <summary>
    /// Returns all standard VABOrganizer subcategory names.
    /// </summary>
    internal static string[] GetSubcategories()
    {
        InitializeSubcategories();

        return standardSubcategories
            .OrderBy(s => s)
            .ToArray();
    }

    /// <summary>
    /// Determines whether a standard subcategory exists.
    /// </summary>
    internal static bool IsValidSubcategory(string name)
    {
        InitializeSubcategories();

        return !string.IsNullOrEmpty(name) &&
            standardSubcategories.Contains(name);
    }

    /// <summary>
    /// Removes the VABOrganizer configuration from a part.
    /// </summary>
    internal static void RemoveVABOrganizer(ConfigNode partConfig)
    {
        partConfig = GetPartNode(partConfig);

        if (partConfig == null)
            return;

        partConfig.RemoveNodes(NodeName);
        partConfig.RemoveNodes(ConditionalNodeName);
    }

    #endregion

    #region Helper Methods

    private static ConfigNode GetPartNode(ConfigNode config)
    {
        if (config == null)
            return null;

        if (string.Equals(
            config.name,
            "PART",
            StringComparison.OrdinalIgnoreCase))
            return config;

        return config.GetNode("PART");
    }

    /// <summary>
    /// Resolves a subcategory using a preferred identifier
    /// or the assignment of a representative stock part.
    /// </summary>
    private static string Resolve(
        string preferred,
        params string[] referenceParts)
    {
        InitializeSubcategories();

        // Use the preferred identifier if it exists.
        if (!string.IsNullOrEmpty(preferred) &&
            standardSubcategories.Contains(preferred))
            return preferred;

        // Otherwise check representative stock parts.
        foreach (string partName in referenceParts)
        {
            string subcategory;

            if (stockSubcategories.TryGetValue(
                NormalizePartName(partName),
                out subcategory))
                return subcategory;
        }

        return null;
    }

    #endregion

    #region Part Classification

    /// <summary>
    /// Determines the most appropriate standard VABOrganizer
    /// subcategory for the supplied part configuration.
    ///
    /// Does not modify the supplied configuration.
    /// </summary>
    internal static string DetermineSubcategory(ConfigNode part)
    {
        part = GetPartNode(part);

        if (part == null)
            return null;

        InitializeSubcategories();

        string category =
            (part.GetValue("category") ?? "")
            .Trim()
            .ToLowerInvariant();

        string text = string.Join(" ", new[]
        {
            part.GetValue("name") ?? "",
            part.GetValue("title") ?? "",
            part.GetValue("tags") ?? ""
        }).ToLowerInvariant();

        int crewCapacity;

        int.TryParse(
            part.GetValue("CrewCapacity"),
            out crewCapacity);

        ConfigNode[] modules = part.GetNodes("MODULE");

        var moduleNames = new HashSet<string>(
            modules.Select(m => m.GetValue("name") ?? ""),
            StringComparer.OrdinalIgnoreCase);

        var resources = new HashSet<string>(
            part.nodes.Cast<ConfigNode>()
                .Where(r => r.name == "RESOURCE" || r.name.StartsWith("RESOURCE:NEEDS[", StringComparison.Ordinal))
                .Select(r => r.GetValue("name") ?? ""),
            StringComparer.OrdinalIgnoreCase);

        ConfigNode[] engines = modules
            .Where(m =>
                (m.GetValue("name") ?? "").StartsWith(
                    "ModuleEngines",
                    StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var propellants = new HashSet<string>(
            engines
                .SelectMany(m => m.GetNodes("PROPELLANT"))
                .Select(p => p.GetValue("name") ?? ""),
            StringComparer.OrdinalIgnoreCase);

        Func<string, bool> HasModule = moduleNames.Contains;
        Func<string, bool> HasResource = resources.Contains;
        Func<string, bool> HasPropellant = propellants.Contains;

        Func<string, bool> HasText = value =>
            text.Contains(value.ToLowerInvariant());

        // Determine the subcategory according to the
        // stock KSP part category.
        switch (category)
        {
            #region Command Pods

            case "pods":

                if (HasModule("ModuleCommand"))
                {
                    if (crewCapacity == 0)
                    {
                        return Resolve(
                            "probes",
                            "probeCoreOcto_v2",
                            "probeCoreOcto",
                            "probeCoreHex_v2");
                    }

                    if (HasText("cockpit"))
                    {
                        return Resolve(
                            "cockpits",
                            "Mark1Cockpit",
                            "Mark2Cockpit",
                            "mk2Cockpit_Standard");
                    }

                    if (HasText("lander") ||
                        HasText("landing can"))
                    {
                        return Resolve(
                            "landers",
                            "landerCabinSmall",
                            "mk2LanderCabin_v2",
                            "mk2LanderCabin");
                    }

                    if (HasText("rover"))
                    {
                        return Resolve(
                            null,
                            "roverBody");
                    }

                    return Resolve(
                        "pods",
                        "mk1pod_v2",
                        "mk1pod",
                        "mk1-3pod");
                }

                if (crewCapacity > 0)
                {
                    return Resolve(
                        null,
                        "crewCabin",
                        "mk3CrewCabin");
                }

                break;

            #endregion

            #region Fuel Tanks

            case "fueltank":

                if (HasResource("LiquidFuel") &&
                    HasResource("Oxidizer"))
                {
                    return Resolve(
                        "lfo",
                        "fuelTank",
                        "fuelTank.long",
                        "fuelTankSmall");
                }

                if (HasResource("LiquidFuel"))
                {
                    return Resolve(
                        "lf",
                        "MK1Fuselage",
                        "mk2FuselageLongLFO");
                }

                if (HasResource("MonoPropellant"))
                {
                    return Resolve(
                        "monoprop",
                        "RCSFuelTank",
                        "RCSTank1-2",
                        "rcsTankMini");
                }

                if (HasResource("XenonGas"))
                {
                    return Resolve(
                        "xenon",
                        "xenonTank",
                        "xenonTankRadial",
                        "xenonTankLarge");
                }

                if (HasResource("Ore"))
                {
                    return Resolve(
                        "resources",
                        "LargeTank",
                        "SmallTank",
                        "RadialOreTank");
                }

                if (HasResource("LqdHydrogen") ||
                    HasResource("LqdMethane"))
                {
                    return Resolve(
                        "cryogenic",
                        "LargeTank");
                }

                if (resources.Count > 0)
                {
                    return Resolve(
                        "resources",
                        "LargeTank");
                }

                break;

            #endregion

            #region Engines

            case "engine":

                // Multi-mode air-breathing engines.
                if (HasModule("MultiModeEngine") &&
                    HasPropellant("IntakeAir"))
                {
                    return Resolve(
                        null,
                        "RAPIER");
                }

                // Solid rocket boosters.
                if (HasPropellant("SolidFuel"))
                {
                    return Resolve(
                        "solidEngines",
                        "solidBooster1-1",
                        "solidBooster",
                        "MassiveBooster");
                }

                // Jet engines.
                if (HasPropellant("IntakeAir"))
                {
                    return Resolve(
                        "jetEngines",
                        "JetEngine",
                        "turboFanEngine",
                        "turboJet");
                }

                // Electric propulsion.
                if (HasPropellant("XenonGas"))
                {
                    return Resolve(
                        "electricEngines",
                        "ionEngine");
                }

                // Nuclear thermal engines.
                if (HasText("nuclear") ||
                    HasText("atomic") ||
                    engines.Any(e =>
                        string.Equals(
                            e.GetValue("engineType"),
                            "Nuclear",
                            StringComparison.OrdinalIgnoreCase)))
                {
                    return Resolve(
                        "nuclearEngines",
                        "nuclearEngine");
                }

                // Cryogenic engines.
                if (HasPropellant("LqdHydrogen") ||
                    HasPropellant("LqdMethane"))
                {
                    return Resolve("cryogenicEngines");
                }

                // Monopropellant engines.
                if (HasPropellant("MonoPropellant"))
                {
                    return Resolve(
                        "monopropEngines",
                        "omsEngine");
                }

                // Conventional liquid rocket engines.
                if (HasPropellant("LiquidFuel") &&
                    HasPropellant("Oxidizer"))
                {
                    return Resolve(
                        "lfoEngines",
                        "liquidEngine2",
                        "liquidEngine",
                        "liquidEngine3");
                }

                if (HasModule("ModuleRCS") ||
                    HasModule("ModuleRCSFX"))
                {
                    return Resolve(
                        "rcs",
                        "RCSBlock_v2",
                        "RCSBlock");
                }

                break;

            #endregion

            #region Control

            case "control":

                if (HasModule("ModuleRCS") ||
                    HasModule("ModuleRCSFX"))
                {
                    return Resolve(
                        "rcs",
                        "RCSBlock_v2",
                        "RCSBlock",
                        "linearRcs");
                }

                if (HasModule("ModuleReactionWheel"))
                {
                    return Resolve(
                        "sas",
                        "sasModule",
                        "advSasModule",
                        "asasmodule1-2");
                }

                break;

            #endregion

            #region Structural

            case "structural":

                if (HasModule("CModuleStrut"))
                {
                    return Resolve(
                        "struts",
                        "strutConnector");
                }

                if (HasModule("CModuleFuelLine"))
                {
                    return Resolve(
                        null,
                        "fuelLine");
                }

                if (HasText("adapter") ||
                    HasText("adaptor"))
                {
                    return Resolve(
                        "adapters",
                        "adapterSmallMiniTall",
                        "adapterSmallMiniShort",
                        "largeAdapter");
                }

                if (HasText("hub"))
                {
                    return Resolve(
                        "hubs",
                        "stationHub");
                }

                if (HasText("truss") ||
                    HasText("girder") ||
                    HasText("beam"))
                {
                    return Resolve(
                        "trusses",
                        "trussPiece1x",
                        "trussPiece3x",
                        "structuralIBeam2");
                }

                if (HasText("panel") ||
                    HasText("plate"))
                {
                    return Resolve(
                        "panels",
                        "structuralPanel1",
                        "structuralPanel2");
                }

                if (HasText("tube"))
                {
                    return Resolve(
                        "tubes",
                        "Tube1",
                        "Tube2",
                        "Tube3");
                }

                break;

            #endregion

            #region Coupling

            case "coupling":

                if (HasModule("ModuleDockingNode"))
                {
                    return Resolve(
                        "dockingPorts",
                        "dockingPort2",
                        "dockingPort1",
                        "dockingPort3");
                }

                if (HasModule("LaunchClamp"))
                {
                    return Resolve(
                        "launchClamps",
                        "launchClamp1");
                }

                if (HasModule("ModuleAnchoredDecoupler"))
                {
                    return Resolve(
                        "radialDecouplers",
                        "radialDecoupler",
                        "radialDecoupler1-2");
                }

                if (HasModule("ModuleDecouple"))
                {
                    if (HasText("separator"))
                    {
                        return Resolve(
                            "separators",
                            "Separator_1",
                            "Separator_2");
                    }

                    return Resolve(
                        "decouplers",
                        "Decoupler_1",
                        "Decoupler_2");
                }

                if (HasText("engine plate"))
                {
                    return Resolve(
                        null,
                        "EnginePlate1p5",
                        "EnginePlate2",
                        "EnginePlate3");
                }

                break;

            #endregion

            #region Payload

            case "payload":

                if (HasModule("ModuleProceduralFairing"))
                {
                    return Resolve(
                        "fairings",
                        "fairingSize1",
                        "fairingSize2",
                        "fairingSize3");
                }

                if (HasModule("ModuleCargoBay"))
                {
                    if (HasText("service"))
                    {
                        return Resolve(
                            "serviceBays",
                            "ServiceBay_125",
                            "ServiceBay_250");
                    }

                    return Resolve(
                        "cargoBays",
                        "mk2CargoBayS",
                        "mk2CargoBayL",
                        "mk3CargoBayS");
                }

                break;

            #endregion

            #region Aerodynamics

            case "aero":
            case "aerodynamic":

                if (HasModule("ModuleResourceIntake"))
                {
                    return Resolve(
                        "intakes",
                        "CircularIntake",
                        "ramAirIntake",
                        "airScoop");
                }

                if (HasModule("ModuleControlSurface"))
                {
                    return Resolve(
                        "controlSurfaces",
                        "StandardCtrlSrf",
                        "AdvancedCanard");
                }

                if (HasModule("ModuleLiftingSurface"))
                {
                    return Resolve(
                        "wings",
                        "wingConnector",
                        "wingConnector2",
                        "deltaWing");
                }

                if (HasText("nose") ||
                    HasText("cone"))
                {
                    return Resolve(
                        "noses",
                        "noseCone",
                        "avionicsNoseCone",
                        "pointyNoseConeA");
                }

                if (HasText("airbrake") ||
                    HasText("air brake"))
                {
                    return Resolve(
                        null,
                        "airbrake1");
                }

                break;

            #endregion

            #region Ground

            case "ground":

                if (HasModule("ModuleWheelMotor"))
                {
                    return Resolve(
                        "wheels",
                        "roverWheel1",
                        "roverWheel2",
                        "roverWheel3");
                }

                if (HasModule("ModuleWheelBase") ||
                    HasModule("ModuleWheelSteering") ||
                    HasModule("ModuleWheelBrakes") ||
                    HasModule("ModuleWheelDeployment"))
                {
                    if (HasText("leg"))
                    {
                        return Resolve(
                            "landingLegs",
                            "landingLeg1",
                            "landingLeg1-2",
                            "miniLandingLeg");
                    }

                    return Resolve(
                        "landingGear",
                        "SmallGearBay",
                        "GearSmall",
                        "GearMedium");
                }

                break;

            #endregion

            #region Thermal

            case "thermal":

                if (HasModule("ModuleAblator") ||
                    HasResource("Ablator"))
                {
                    return Resolve(
                        "heatShields",
                        "HeatShield1",
                        "HeatShield2",
                        "HeatShield3");
                }

                if (HasModule("ModuleDeployableRadiator"))
                {
                    return Resolve(
                        null,
                        "foldingRadSmall",
                        "foldingRadMed",
                        "foldingRadLarge");
                }

                if (HasModule("ModuleActiveRadiator"))
                {
                    return Resolve(
                        null,
                        "radPanelSm",
                        "radPanelEdge",
                        "radPanelLg");
                }

                break;

            #endregion

            #region Electrical

            case "electrical":

                if (HasModule("ModuleDeployableSolarPanel"))
                {
                    return Resolve(
                        "solarPanels",
                        "solarPanels4",
                        "solarPanels5",
                        "largeSolarPanel");
                }

                if (HasModule("ModuleGenerator"))
                {
                    return Resolve(
                        null,
                        "rtg");
                }

                if (HasModule("ModuleResourceConverter"))
                {
                    return Resolve(
                        "fuelCells",
                        "FuelCell",
                        "FuelCellArray");
                }

                if (HasResource("ElectricCharge"))
                {
                    return Resolve(
                        "batteries",
                        "batteryPack",
                        "batteryBank",
                        "batteryBankLarge");
                }

                break;

            #endregion

            #region Communication

            case "communication":

                foreach (ConfigNode module in modules)
                {
                    if (!string.Equals(
                        module.GetValue("name"),
                        "ModuleDataTransmitter",
                        StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (string.Equals(
                        module.GetValue("antennaType"),
                        "RELAY",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return Resolve(
                            "relay",
                            "RelayAntenna5",
                            "RelayAntenna50",
                            "RelayAntenna100");
                    }
                }

                if (HasModule("ModuleDataTransmitter"))
                {
                    return Resolve(
                        "direct",
                        "longAntenna",
                        "mediumDishAntenna",
                        "commDish");
                }

                break;

            #endregion

            #region Science

            case "science":

                if (HasModule("ModuleScienceLab"))
                {
                    return Resolve(
                        null,
                        "Large_Crewed_Lab");
                }

                if (HasModule("ModuleScienceExperiment"))
                {
                    return Resolve(
                        "science",
                        "GooExperiment",
                        "science_module",
                        "sensorThermometer");
                }

                if (HasModule("ModuleScienceContainer"))
                {
                    return Resolve(
                        "scienceStorage",
                        "ScienceBox");
                }

                if (HasModule("ModuleResourceScanner") ||
                    HasModule("ModuleOrbitalSurveyor"))
                {
                    return Resolve(
                        null,
                        "SurveyScanner",
                        "SurfaceScanner",
                        "OrbitalScanner");
                }

                break;

            #endregion

            #region Utility

            case "utility":

                if (HasModule("ModuleParachute"))
                {
                    return Resolve(
                        "parachutes",
                        "parachuteSingle",
                        "parachuteLarge",
                        "parachuteRadial");
                }

                if (HasModule("ModuleLight"))
                {
                    return Resolve(
                        "lights",
                        "spotLight1_v2",
                        "spotLight2_v2",
                        "spotLight1");
                }

                if (HasModule("ModuleGrappleNode"))
                {
                    return Resolve(
                        null,
                        "GrapplingDevice");
                }

                if (HasModule("ModuleResourceHarvester"))
                {
                    return Resolve(
                        null,
                        "RadialDrill",
                        "MiniDrill");
                }

                if (HasModule("ModuleResourceConverter"))
                {
                    return Resolve(
                        null,
                        "ISRU",
                        "MiniISRU");
                }

                if (HasModule("ModuleResourceScanner") ||
                    HasModule("ModuleOrbitalSurveyor"))
                {
                    return Resolve(
                        null,
                        "SurveyScanner",
                        "SurfaceScanner",
                        "OrbitalScanner");
                }

                if (HasText("ladder") ||
                    HasText("ladder rung"))
                {
                    return Resolve(
                        "ladders",
                        "ladder1",
                        "telescopicLadder",
                        "telescopicLadderBay");
                }

                if (HasModule("ModuleInventoryPart"))
                {
                    return Resolve(
                        null,
                        "smallCargoContainer",
                        "ConformalStorageUnit");
                }

                if (HasModule("ModuleCargoBay"))
                {
                    return Resolve(
                        "serviceBays",
                        "ServiceBay_125");
                }

                if (crewCapacity > 0)
                {
                    return Resolve(
                        null,
                        "crewCabin",
                        "mk3CrewCabin");
                }

                break;

            #endregion

            #region Robotics

            case "robotics":

                if (HasModule("ModuleRoboticServoHinge"))
                {
                    return Resolve(
                        "hinges",
                        "hinge_01",
                        "hinge_03",
                        "hinge_04");
                }

                if (HasModule("ModuleRoboticServoPiston"))
                {
                    return Resolve(
                        "pistons",
                        "piston_01",
                        "piston_02",
                        "piston_03");
                }

                if (HasModule("ModuleRoboticServoRotor"))
                {
                    return Resolve(
                        "rotors",
                        "rotor_01",
                        "rotor_02",
                        "rotor_03");
                }

                if (HasModule("ModuleRoboticServoRotation"))
                {
                    return Resolve(
                        "servos",
                        "rotoServo_00",
                        "rotoServo_02",
                        "rotoServo_03");
                }

                if (HasModule("ModuleRoboticController"))
                {
                    return Resolve(
                        null,
                        "controller1000");
                }

                break;

            #endregion

            #region Cargo

            case "cargo":

                if (HasModule("ModuleInventoryPart"))
                {
                    return Resolve(
                        null,
                        "smallCargoContainer",
                        "ConformalStorageUnit");
                }

                if (HasText("jetpack"))
                {
                    return Resolve(
                        null,
                        "evaJetpack");
                }

                if (HasText("parachute"))
                {
                    return Resolve(
                        null,
                        "evaChute");
                }

                break;

            #endregion
        }

        // If this is a known stock part, use its assignment.
        string partName = part.GetValue("name");

        if (!string.IsNullOrEmpty(partName))
        {
            string stockSubcategory;

            if (stockSubcategories.TryGetValue(
                NormalizePartName(partName),
                out stockSubcategory))
                return stockSubcategory;
        }

        // Preserve a valid existing subcategory when
        // automatic classification cannot identify one.
        ConfigNode existing =
            part.GetNode(NodeName) ??
            part.GetNode(ConditionalNodeName);

        if (existing != null)
        {
            string existingSubcategory =
                existing.GetValue("organizerSubcategory");

            if (IsValidSubcategory(existingSubcategory))
                return existingSubcategory;
        }

        // Unable to classify this part.
        return null;
    }

    #endregion
}
