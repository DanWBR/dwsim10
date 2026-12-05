==================================================
DWSIM - Open Source Process Simulator
Version 11.0.0
Copyright (c) 2017-2026 Daniel Wagner and contributors
Copyright (c) 2008-2016 Daniel Wagner, Gregor Reichert, Gustavo Leon
==================================================

DWSIM is a software for modeling, simulation and optimization of steady-state and dynamic chemical processes.

==================================================
DISCLAIMER
==================================================

The data and information within DWSIM has been obtained from a wide variety of literature sources.  While reasonable care has been exercised in the collection of data and testing of this software, the author of DWSIM disclaims any warranty, expressed or implied, as to the accuracy or reliability of the data or calculations contained therein. The results of calculations obtained from DWSIM yield approximate results, which will not always be suitable for every application.

The software is designed for use by trained professional personnel and is not a substitute for sound professional judgment.  It is the sole responsibility of the user to validate the data presented by DWSIM and to determine whether the results of this program are accurate and suitable for any specific purpose.  No guarantee of accuracy or fitness for any purpose is expressed or implied.  The author strongly recommends that the data be checked against other sources and/or methods before use and application.  The author shall not be held liable for any direct, indirect, consequential or incidental damages incurred through use of the data or calculations. 

==================================================
LICENSE
==================================================

DWSIM is licensed under the GNU General Public License (GPL) Version 3.
 
==================================================
SYSTEM REQUIREMENTS
==================================================

Desktop application (self-contained, no .NET runtime installation required):

- Windows 10 or later (x64 or ARM64)
- Linux, a recent 64-bit distribution such as Ubuntu 22.04 or later (x64 or ARM64)
- macOS 12 or later (Intel or Apple Silicon)
- 4 GB RAM recommended, about 1 GB of free disk space
- No dedicated GPU required

==================================================
VERSION HISTORY / CHANGELOG
==================================================

The full changelog including souce code changes can be viewed at https://github.com/DanWBR/dwsim11/commits/windows

Version 11.0.0

- [NEW] DWSIM 3D (CAD Tools > 3D Designer/Viewer): the flowsheet as a 3D plant that stays in step with the simulation, in both interfaces and on Windows, Linux and macOS, sized from the equipment results, with day and night, weather, operators on rounds, maintenance crews, flyby videos and a person who walks the plant, turns hand valves and reads local gauges
- [NEW] DWSIM 3D site builder: buildings, roads, fences, trees, vehicles, safety items and utilities around the plant, whose costs and materials can feed the Techno-Economic Analysis and the Life Cycle Assessment
- [NEW] DWSIM 3D plant model import: a 3D model of the plant from a plant design program (3D DWF or DWFX), IFC, glTF, OBJ, STL, PLY or FBX, or STEP, IGES, Rhino and FreeCAD through SolidCraft, shown in the place of the equipment
- [NEW] DWSIM 3D in dynamic mode: liquid levels, valve openings, running machines and burner glow on the equipment, and with a digital twin the plant and model values of each object with their residuals
- [NEW] Plant View, Plant Designer and Flare in 3D (Plus): the pipe network shown and drawn on the plant in 3D, and the flare stack at its real size in the DWSIM 3D window with its flame and the radiation over the plant
- [NEW] Field operator in the Operator Training Simulator (Plus): a second trainee walks the plant in the DWSIM 3D window, turns hand valves, reads local gauges and talks to the board operator on a radio
- [NEW] Digital Twin (Plus): a dynamic flowsheet that follows a running plant over OPC UA, with equipment health, data reconciliation that finds a faulty instrument, real-time optimization in advisory mode, a historian, forecasts and writes within limits, and a service that serves read-only 3D screens to the control room
- [NEW] Digital Twin in the DWSIM 3D window (Plus): the suspect instrument and the optimum shown on the plant, field rounds to a local gauge whose reading goes into the reconciliation, a time bar from the history to the forecast, maintenance work orders from the health trends, alarms that take the view to the instrument, --focus for control-room screens, and the live flare
- [NEW] Digital Twin training exercises (Plus): Training exercise... on the History tab turns a period of the plant's history into an Operator Training scenario that starts from the twin's copy of the model and plays back the recorded inputs and hidden faults
- [NEW] Process Safety menu (Plus): a HAZOP study that takes its nodes, causes and safeguards from the flowsheet, and a Preliminary Hazard Analysis of releases, fires, explosions and clouds shown over the plant in the DWSIM 3D window
- [NEW] Export 3D Plant Model: a general arrangement drawing (plan and two elevations, item tags, title block) is drawn in SolidCraft and saved as PDF
- [NEW] Export 3D Plant Model: optional glTF model of the plant (.glb)
- [NEW] Download and install of new versions (Options in the classic interface, Preferences in the cross-platform one): when the startup check finds a newer version, DWSIM offers to download the installer of its edition and platform, checks it against the checksum of the release and installs it when DWSIM closes; the installer wizard on Windows, the new DWSIM.app over the installed one on macOS, the Debian package with the system password dialog on Linux, and DWSIM starts again on macOS and Linux; a portable copy opens the release page
- [NEW] Sulfuric Acid (H2O-H2SO4-SO3) property package (Plus): water, sulfuric acid and sulfur trioxide from dilute acid to oleum, with H2SO4, H2O and SO3 in the vapour at their equilibrium and the heats of absorption and dilution in the enthalpy
- [NEW] Strong Acid Tower (Plus): drying tower and SO3 absorbers on theoretical stages with adiabatic flashes, reporting the SO3 absorbed, the acid strengths, the acid cooler duty and the dew point of the gas
- [NEW] SO2 Converter Bed (Plus): adiabatic vanadium catalyst bed that converts SO2 to SO3 up to a set approach to equilibrium
- [NEW] Sulfur-burning double contact sulfuric acid plant in the Case Library, tutorial A13 and a User Guide part on the sulfuric acid tools
- [NEW] Vegetable Oils (NRTL) property package (Plus): soybean oil, miscella, meal, hexane and water vapours and the refining streams, with NRTL pairs fitted to open data, the density, heat capacity and viscosity of soybean oil, and a three-phase flash that keeps the meal solids solid
- [NEW] Soybean compounds in the additional compounds folder: meal protein, sugars, fibre and ash, squalene, tocopherols, sitosterol, linoleic and linolenic acid with corrected vapor pressures, phosphatides, soaps, refining chemicals and bleaching earth
- [NEW] Soybean Stream Analysis (Plus): reads and writes seed, meal, miscella, crude oil and refined oil streams in the quantities of a crushing plant and a refinery (oil, protein, hexane, free fatty acids, iodine value, phosphorus, soap, tocopherols)
- [NEW] Percolation Extractor, Desolventizer-Toaster and Meal Dryer-Cooler (Plus): hexane extraction of oilseed flakes on ideal stages, desolventizing and toasting with sparge steam, and drying and cooling of the meal with air
- [NEW] Oil Degummer, Caustic Neutralizer, Oil Bleacher and Oil Deodorizer (Plus): water or acid degumming, caustic neutralization with washing and the heats of reaction, bleaching with a Freundlich isotherm, and steam stripping on cross-flow trays or counter-current stages with the trans fatty acids formed
- [NEW] Soybean crushing plant with an oil refinery in the Case Library, tutorial A14 and a User Guide part on the soybean tools
- [NEW] Corn compounds in the additional compounds folder: corn starch, protein and ash, corn dextrins, maltotriose and succinic acid, with carbohydrate enthalpies that give the measured heat of starch hydrolysis
- [NEW] Sugar Solutions package (Plus): corn mashes, beers and stillages, with maltose, maltotriose and dextrins as dissolved solids, starch, protein and fibre as solids, and the Corn Stream Analysis quantities as stream properties
- [NEW] Corn Stream Analysis (Plus): reads and writes corn, mash, liquefact, beer, stillage, syrup, wet cake and DDG streams in the quantities of a dry-grind plant (solids, starch, DE, ethanol g/L and % v/v, oil, protein, fibre), with ten presets
- [NEW] Starch Liquefaction, SSF Fermenter and DDG Rotary Drum Dryer (Plus): jet cook and liquefaction to a set DE, simultaneous saccharification and fermentation in batch or cascade, and direct-fired drying of wet cake and syrup into DDG
- [NEW] Corn-only dry-grind ethanol plant in the Case Library, tutorial A15 and a User Guide part on the corn ethanol tools
- [NEW] Orange juice compounds in the additional compounds folder: d-limonene, alpha-pinene, myrcene, valencene, linalool, ethyl butyrate, citric acid, the juice non-sugars and the pulp solids
- [NEW] Sugar Solutions package (Plus): orange juices, with citric acid and the juice non-sugars fitted to the water activity of citric acid and the boiling point rise of orange juice, the aroma compounds as Henry solutes, and the Orange Juice Stream Analysis quantities as stream properties
- [NEW] Orange Juice Stream Analysis (Plus): reads and writes fruit, juice, FCOJ, essence, oil, emulsion, peel residue and pellet streams in the quantities of a juice plant (Brix, acidity, ratio, insoluble solids, recoverable oil, aroma), with nine presets
- [NEW] TASTE Evaporator, Essence Recovery and Peel Oil Recovery (Plus): multiple-effect juice evaporation to a set Brix with preheaters, pasteurization and condensate flash, distillation of the first effect condensate into the water phase essence and the essence oil, and cold-pressed peel oil with a d-limonene stripper
- [NEW] Orange juice plant in the Case Library, tutorial A16 and a User Guide part on the orange juice tools
- [NEW] Ethanol Dehydration Reactor and Caustic Wash Tower (Plus): fixed bed dehydration of ethanol to ethylene on alumina as an adiabatic bed, an isothermal bed or a heated multitubular reactor, with by-products, the inhibition by fusel propanols and pellet effectiveness factors; and caustic washing of CO2 on stages with the carbonate speciation of the caustic
- [NEW] Green ethylene plant in the Case Library, tutorial A17 and a User Guide part on the green ethylene tools
- [NEW] Fertilizer compounds in the additional compounds folder: fluorapatite, hydroxyapatite, calcium sulfate hemihydrate, orthophosphoric acid, fluorosilicic acid, biuret, ammonium nitrate and silicon tetrafluoride
- [NEW] Urea (Synthesis Loop) and Urea (Recirculation and Finishing) property packages (Plus): ammonia, CO2, water, urea and biuret with the carbamate speciated internally, for the HP loop at 140 to 200 bar and for the recirculation and the evaporators, with urea crystallization
- [NEW] Phosphoric Acid (H3PO4-H2O) and Ammonium Nitrate (NH4NO3-H2O) property packages (Plus): wet-process acid and its slurries up to 85 % H3PO4, and ammonium nitrate from the dilute solution to the melt and the prills, with the NH3 and HNO3 of its dissociation in the vapour
- [NEW] Urea Reactor, Urea Stripper and Prill Tower (Plus): stirred tanks in series with the kinetics of carbamate dehydration and biuret, counter-current stripping stages heated by steam, and prilling of urea or ammonium nitrate melts with air
- [NEW] Phosphoric Acid Digester, Phosphogypsum Filter and AN Neutralizer (Plus): attack of phosphate rock to the dihydrate or the hemihydrate with the fluorine split and a vacuum flash cooler option, counter-current washing of the gypsum cake, and neutralisation of ammonia with nitric acid with the steam, its nitrogen losses and the margin to crystallization
- [NEW] Urea CO2 stripping plant and phosphoric acid dihydrate plant in the Case Library, tutorial A18 on an ammonium nitrate plant and a User Guide part on the fertilizer tools
- [NEW] Chlor-alkali compounds in the additional compounds folder: hypochlorous acid, sodium hypochlorite, sodium bisulfite and magnesium hydroxide (brucite)
- [NEW] Chlor-Alkali (NaCl-NaOH-H2O) property package (Plus): brine and caustic soda with the Pitzer model of Lach (2015) for the water activity and the salt solubility, enthalpies from the NBS dilution enthalpies and measured specific heats, halite precipitation and chlorine by Henry's law
- [NEW] Membrane Electrolyzer (Plus): the cell room of a membrane chlor-alkali plant with the current efficiency, the water transport, the oxygen and chlorate from the hydroxide that crosses back, a k-factor or a detailed cell voltage, the energy per t of chlorine and the heat balance
- [NEW] Membrane chlor-alkali plant in the Case Library, tutorial A19 on a chlor-alkali cell room and a User Guide part on the chlor-alkali tools
- [NEW] Cement and lime compounds in the additional compounds folder: limestone, magnesite, dolomite, periclase, the clinker phases C3S, C2S, C3A, C4AF and C2F, and petroleum coke
- [NEW] Cyclone Preheater, Calciner, Rotary Kiln and Grate Cooler (Plus): the kiln line of a dry-process cement plant, with the stage temperatures of the preheater, the calcination of the hot meal, the clinker phases by Bogue with LSF, SM and AM, the secondary and tertiary air, and fuel flows from the heat balance
- [NEW] Dry-process cement clinker plant in the Case Library, tutorial A20 on a cement kiln line and a User Guide part on the cement and lime tools
- [NEW] Wastewater compounds in the additional compounds folder: the fractions of the IWA activated sludge models and of the BSM2 digester interfaces, the nitrogen species and bacteria of the nitrous oxide and deammonification models, and the ions, minerals and ferric oxides of the plant-wide physico-chemistry, in the units a laboratory reports
- [NEW] Wastewater Stream Analysis (Plus): COD, BOD5, the nitrogen and phosphorus forms, TSS, alkalinity, pH, the saturation indices and the fecal coliforms of any stream, checked against CONAMA 430/2011 and the BSM1 limits
- [NEW] Wastewater Influent, Activated Sludge Bioreactor, Secondary and Primary Clarifiers, Sludge Thickener, Sludge Dewatering and Sludge Digester (ADM1) (Plus): the BSM1 and BSM2 plants with ASM1, ASM2d, ASM3 and the NDHA nitrous oxide model, DO and nitrate PI loops with the BSM sensor classes, MBR and oxidation ditch options, the pH of every tank, iron dosing, and the BSM influent files and generator in dynamic mode
- [NEW] UASB Reactor, Trickling Filter, Stabilization Pond, API Oil-Water Separator, Dissolved Air Flotation, Chemical Dosing, pH Neutralization, Equalization Tank, Tertiary Filter, Chlorine Contact and UV Disinfection (Plus): the anaerobic route of Brazilian sewage plants, industrial pretreatment and the polishing and disinfection of the effluent
- [NEW] Moving Bed and Membrane Aerated Biofilm Reactors, Sequencing Batch Reactor, Deammonification Reactor and Chemical Precipitation Reactor (Plus): one-dimensional biofilms, batch cycles with aerobic granular sludge, sidestream partial nitritation and anammox, and struvite, CO2 stripping and lime or metal-salt reactors
- [NEW] Wastewater Sensor, Effluent Quality Monitor, Biogas Holder, Biogas CHP Engine, Biogas Boiler and Biogas Flare (Plus): online sensors and samplers, the benchmark indices over a time window, and electricity and heat from the digester gas
- [NEW] Activated Sludge Designer (Plus): design of an activated sludge plant by ATV-DVWK-A 131, Metcalf and Eddy or NBR 12209, which Apply writes into the bioreactor
- [NEW] Uncertainty and Calibration (Plus): Monte Carlo with Latin hypercube sampling, and parameter estimation against steady-state cases or dynamic time series, on any flowsheet
- [NEW] Wastewater rows in the Techno-Economic Analysis and the Life Cycle Assessment, with the N2O and methane of the treatment and the credits for the electricity and heat of the biogas
- [NEW] Seventeen wastewater plants in the Case Library, from BSM1 and BSM2 to UASB sewage plants, industrial effluents, MBBR with deammonification, SBR, MBR and BSM2 with phosphorus and iron, tutorials A21 to A23 and a User Guide part on the wastewater tools
- [NEW] Simulation wizard: urea, sulfuric acid, phosphoric acid, chlor-alkali, cement clinker, green ethylene, soybean crushing and refining, orange juice concentrate and corn ethanol processes, with the Case Library plants as ready-made simulations
- [NEW] Simulation Report (Results menu, both interfaces): a report built from sections (flow diagram, basis, stream table, equipment, mass and energy balance, profiles and curves, utilities, sensitivity, optimization, dynamics and diagnostics) with cover, table of contents, preview, templates, branding and a font of your choice, written as PDF, Word, Excel, HTML, CSV or text; it replaces the old results report
- [NEW] Simulation Report (Plus): sections for the HAZOP, LOPA and MOC studies (Premium) and for the Techno-Economic Analysis and the Life Cycle Assessment (Premium+) of the flowsheet
- [NEW] FluentAPI and MCP server: Flowsheet.GenerateReport and the dwsim_report_options and dwsim_report_generate tools write the simulation report
- [NEW] AI assistant in the DWSIM 3D window: the Ask button or Shift+Enter asks about the selected item, and F12 opens a chat panel that talks to the same assistant as DWSIM
- [NEW] AI assistant: routes a pipe from directions in words, with an elbow at each new corner, lists its fittings and draws a picture of the route
- [CHG] Recycle, Global Broyden: the tear vector now carries each compound's flow and is scaled, so the flowsheet's flow and composition converge too; flowsheets saved on Global Broyden converge in a different number of passes than before
- [CHG] Equilibrium Reactor: a new reactor starts with an internal loop tolerance of 1e-7 (it was 1e-3, which left the outlet up to a few 1e-3 mole fraction away from equilibrium at the same cost); files saved before keep their tolerances and their results
- [CHG] Update check at startup: reads the latest published release of the running edition on GitHub (open edition or Patreon Edition), skips release candidates and shows its list of changes; opens the release page when download and install is off
- [CHG] Help and Tutorials site: the forum links point to the GitHub Discussions
- [CHG] Bayer, Pulp, Sugar and Soybean Stream Analysis: Copy table puts the table of the stream on the clipboard, Export... writes it to a CSV or tab-separated text file, and Export all streams... writes one table with a column for each material stream
- [CHG] Classic version on Windows: doesn't install the native libraries left over from the earlier cross-platform interface (GTK runtime with OpenSSL 1.1.1g and 3.4.0, zlib 1.2.11, Python 3.8 and 3.12) nor 7-Zip 16.00, which DWSIM didn't use and security scanners reported as outdated
- [CHG] OPC client and Operator Training OPC UA server: OPC Foundation stack 1.5.378 in place of 1.4.363; the classic version doesn't install ASP.NET Core 2.2 anymore, and the OPC client connects over opc.tcp only
- [CHG] Bayer, Pulp, Sugar and Soybean Stream Analysis: flows of 100,000 and more show as whole numbers instead of exponent notation
- [CHG] Update 3D Plant Model Data: the labels in the 3D model show the new temperatures and pressures (models exported from 11.0.0 on)
- [CHG] Sugar Solutions package: the yeast biomass compounds are insoluble solids instead of NRTL liquids
- [CHG] Export 3D Plant Model: the labels are flat lettering, which takes a second to build where solid lettering took over a minute, and halves the design file
- [CHG] 3D plant model: each line carries the composition of its stream in mol %, in SolidCraft, the web viewer and the line list
- [CHG] Update 3D Plant Model Data: a line whose size the current flow changes keeps its drawn size, with the new size in its data and a message
- [CHG] 3D plant model: the pipe rack uses standard steel sections (SHS columns, PFC beams), listed with their mass in the material take-off
- [CHG] Drawings: the title block logo can be a PNG, JPEG or BMP picture
- [CHG] Chlorine: critical pressure 79.914 bar (IUPAC) and acentric factor 0.090, so Peng-Robinson gives its vapour pressure within 0.9 % from 240 to 380 K
- [CHG] Evaporator Train: a Boiling point option takes the bubble point of the property package instead of the black liquor boiling point rise
- [CHG] Calcium Oxide, Silicon Dioxide (Quartz) and Iron(III) Oxide (Hematite): heat capacities fitted to the Robie and Hemingway tables up to 1800 K
- [CHG] Lime Kiln: burns limestone and dolomite as well as lime mud, with lime dust and the heat rate and CO2 per tonne of lime
- [CHG] Life Cycle Assessment: the CO2 of a mined limestone or dolomite and of the cement raw meal counts as a process emission
- [CHG] Sensitivity Analysis and Optimization: the results of the last run are saved in the simulation file
- [FIX] SRK and the Peng-Robinson family: a fugacity coefficient that overflowed came back as infinity and failed the flash or the Gibbs reactor
- [FIX] PT flash: a two-phase split that didn't add up to the feed was returned with a mass balance error; it is now solved again with three phases
- [FIX] Conversion reactor: parallel reactions that asked for more of a compound than the feed had gave it a negative outlet flow
- [FIX] Gibbs reactor: a failed minimization could finish without an error
- [FIX] Heater and Cooler editors: with the vapor fraction basis set to kg/kg the calculation type still read Outlet Vapor Mole Fraction
- [FIX] Pipe Network: a source or sink block without its stream stopped the solve with a missing key error
- [FIX] Case Library: in the Patreon Edition, a case that needs a newer Patreon Edition was marked as needing the Patreon Edition
- [FIX] Immiscible water flash: when steam made up most of the vapour, the organic liquid was solved at the total pressure and kept most of its solvent
- [FIX] Three-phase flash: an answer of vapour and nearly pure water dropped the third phase, so water and hexane at 100 C and 5 bar stayed a vapour above the vapor pressure of hexane
- [FIX] Heat of vaporization of additional compounds with an equation and of ChemSep compounds without one, and the CAPE-OPEN heat of vaporization at the normal boiling point
- [FIX] Bayer, Pulp, Sugar and Soybean Stream Analysis: the windows showed the default window icon
- [FIX] 3D plant model picture: with SolidCraft 0.40 and later the render environment step failed and the metal parts came out nearly black; the picture is now lit by a sky, and the camera frames the plant to fill the picture
- [FIX] PH flash with solids: a liquid just below its bubble point could fail and leave the fail-safe calculation, which drops the solids, to return a hot vapour with the wrong enthalpy (a mixer of cake and syrup at 108 C gave 338 C)
- [FIX] Drawings: the revision and status of the CAD settings replaced the ones of the document in the title block (a fire water drawing of revision A came out as revision 0)
- [FIX] PFR: when the reactions ran on the liquid or the vapour of a two-phase stream and the flash left that phase with slightly more of a compound than the whole stream, every volume step added the difference to the outlet, so the products came out above the reactants consumed and the duty carried the excess
- [FIX] Flowsheet: in the dark theme, the property table that shows when the pointer rests on an object had a white panel behind light text
- [FIX] Drawings: when the document's revision differed from the CAD settings, the revision table took the description of the settings ("ORIGINAL ISSUE"); the fire water documents now have their own revision description. The ISO title block also cut identification numbers longer than 24 characters
- [FIX] PC-SAFT: when the flowsheet listed a compound without PC-SAFT parameters, every PC-SAFT stream failed, also the ones that didn't carry it, so a PC-SAFT section couldn't share the flowsheet with a section that uses another package for that compound (elemental sulfur in a Claus unit next to an acid gas absorber)
- [FIX] Shortcut Claus SRU: when the combustion air carried no Oxygen, for example because it was given as the Air compound, the unit recovered no sulfur and didn't report an error; it now stops with a message that explains how to specify the air
- [FIX] Claus SRU, FCC, Coker, Hydrocracker, HDS, Reformer, Isomerization, Alkylation and Blender editors: the Outlet Ports grid offered only material streams, so an energy port such as Waste Heat couldn't be connected from the grid and didn't show the energy stream attached to it; an energy port now lists the energy streams, and the column is headed Stream
- [FIX] Standard property packages: a compound marked as always solid went to the liquid phase in a mixture and took a liquid enthalpy (a calcite, C3S and nitrogen stream at 1000 K came out 3 % low in Peng-Robinson and 69 % low in Raoult's Law)
- [FIX] Undo/Redo (cross-platform interface): when you undid the deletion of a connected object, only its connector lines came back and stayed on the canvas without an owner, and Undo/Redo could stop working for the rest of the session; Undo now restores the object with its connections in one step
- [FIX] Life Cycle Assessment: the contribution analysis counted the raw materials twice, once in the row of their feed stream and once in an Upstream (Raw Materials) row, so the shares added up to more than 100 %; the dominant category of each row is now picked from the normalized impacts
- [FIX] Techno-Economic Analysis: the product stream chosen in the settings was ignored, so every product stream without a price of its own was sold at the product selling price, the by-products and the bottoms included; the selling price now applies to the chosen product stream only
- [FIX] Equilibrium Reactor with Use Previous Solution: a solve that the previous solution led nowhere could run for minutes without returning; the reactor now stops a loop that doesn't make progress and solves again from the default estimates
- [FIX] Vapour-liquid PT flash with an equation of state (nested loops and inside-out): a gas with a little water (0.44 % water, 55 % nitrogen, Peng-Robinson, 30.65 bar) came out all vapour below 40 C although it is below its water dew point; the flash now tests such a vapour for stability and finds the water-rich liquid (discussion #173)
- [CHG] Material stream editor (classic interface): the unit lists next to the temperature, pressure, flows, enthalpy and entropy explain in a tooltip that they set the unit of the number you typed, which DWSIM converts to the units of the flowsheet
- [CHG] Object palette and simulation wizard: new Wastewater Treatment, Fertilizers and Inorganics, and Power and Utilities industries, and Alumina and Minerals is now Minerals and Cement
- [CHG] AI-Assisted Convergence Enhancer: the extension was removed, and flashes and reactors converge with their own methods
- [FIX] Phase envelope of a single compound with Peng-Robinson or SRK: near the critical point the bubble line took the enthalpy of the vapour, so on a P-h diagram it ran into the dew line some bar below the critical point (3.9 bar for propane), and the dew line went past Tc; the saturation pressure now comes from the equation of state, and both lines meet at its critical point

Version 10.3.0

- [NEW] Reservoir Coupling (Patreon, Premium+; Tools > Reservoir Coupling (OPM Flow)): runs a reservoir simulation model with OPM Flow together with the Pipe Network and the plant of the flowsheet; each report step the reservoir gives the well rates and the network the wellhead pressures, and streams of the flowsheet can set injection rates, group production limits and lift gas; the window installs OPM Flow (through WSL on Windows) and generates the black-oil PVT and the lift tables of the reservoir model from the fluid of the flowsheet
- [NEW] PVT Analysis (Patreon, Premium and Premium+; Tools > PVT Analysis): characterizes a reservoir fluid from its laboratory PVT report with a cubic equation of state; splits and lumps the C7+ fraction, simulates the saturation pressure, constant composition expansion, differential liberation, constant volume depletion, separator and swelling tests next to the measured data, fits the heavy fractions by regression, calculates oil and gas viscosities (Lohrenz-Bray-Clark or corresponding states) and the minimum miscibility pressure with an injection gas, sends the fluid to the flowsheet (compounds, property package, stream) and exports a compositional model or black-oil tables for reservoir simulators
- [NEW] Solubility and Solvent Screening (Patreon, Premium+; Utilities > Solubility and Solvent Screening): solubility of a solid solute in the compounds of the flowsheet with the selected property package; solvent ranking at a hot and a cold temperature with the cooling yield, solubility curves, antisolvent study, ICH Q3C(R9) class and limit of each solvent with a filter, measured solubilities compared with the model, .dwsol case files; fit of NRTL parameters to measured solubilities
- [NEW] Crystallizer: Solubility Source option; with Property Package the saturation comes from the solid-liquid equilibrium of the package in the liquor as it is, the crystals leave as a solid phase and the duty includes the heat of crystallization; new results (supersaturation ratio, saturation temperature of the liquor, crystals in the slurry)
- [NEW] User Guide: a Reservoir Coupling part
- [NEW] User Guide: a PVT Analysis part
- [NEW] User Guide: a Solubility and Solvent Screening part
- [NEW] User Guide: a Lyophilizer part
- [NEW] User Guide: a Contact Dryer part
- [NEW] COSMO-SAC property package (Patreon, Premium+): liquid phase activity coefficients predicted from sigma profiles, without binary interaction parameters; LVPP GMHB1808 parametrization and sigma-profile database (1,755 molecules)
- [NEW] Compounds: solid forms (polymorphs), a list of crystalline forms with their fusion data in the compound editor; the Crystallizer and the Solubility and Solvent Screening tool calculate with any form of the list and report the stable one
- [NEW] Compounds: heat capacity difference of fusion (liquid minus solid heat capacity at the melting point), used by the solid-liquid equilibrium; zero by default
- [NEW] Additional compounds: aspirin, paracetamol, 4-aminophenol, ibuprofen, the two intermediates of the ibuprofen synthesis (4-isobutylacetophenone and 1-(4-isobutylphenyl)ethanol) and four of its by-products
- [NEW] Contact Dryer unit operation (Patreon, Premium+): vacuum contact drying of a wet cake in batches, with an agitated bed (filter-dryer, pan, paddle, conical or tumble dryer) or a bed at rest on heated plates (tray dryer); drying time, bed temperature, capacity, duties, drying curve, operating map and the solvents left in the product against the ICH Q3C limits
- [NEW] Lyophilizer unit operation (Patreon, Premium+): freeze drying of aqueous solutions in vials, with the time of the freezing, primary drying and secondary drying steps, the product temperature against the collapse temperature, the capacity of the freeze dryer, cycle charts and an operating map
- [NEW] Import of simulations from other process simulators (Patreon): reads CHEMCAD 7 simulations (.cc7) and, for CHEMCAD 8 and NXT, the report sent to Excel; converts mixers, dividers, flashes, valves, pumps, compressors, expanders, heat exchangers, fired heaters, the SCDS and Tower columns and the equilibrium and Gibbs reactors, and compares the streams with the results saved in the simulation
- [NEW] Sugar Solutions property package (Patreon, Premium+): S-UNIFAC for water, sucrose, glucose and fructose fitted to the solubility of sucrose, the boiling point elevation of sugar solutions and the solubility coefficient of cane molasses; ethanol and the other non-sugar compounds by NRTL with distillation parameters for ethanol, water and the higher alcohols; cane ash and organic non-sugars dissolved, fibre and mud solids solid; ICUMSA density to 95 C and a 100-150 C correlation, viscosity with the purity term, heat capacity, thermal conductivity and surface tension of sugar solutions; Brix, purities, ART and ethanol degrees as stream properties; analytical derivatives for the flashes and the Naphtali-Sandholm column solver
- [NEW] Additional compounds: sugarcane fibre, cane ash, cane organic non-sugars and cane mud solids
- [NEW] Sugar Stream Analysis (Patreon, Premium+; Utilities): Brix, pol, purities, impurities, crystal content, saturation, supersaturation, solubility coefficient and boiling point elevation of a stream; sets a stream from its Brix, purity and impurity ratios; ART, ART flow, theoretical ethanol, INPM and GL degrees; presets for mixed juice, clarified juice, syrup, final molasses and fermentation must
- [NEW] Welcome screen: details panel for the selected simulation (picture of the flowsheet, description, property packages, compounds, unit operations, process type and key compounds) with an Open button; a click on the picture opens it in a larger window; the picture is saved in the .dwxmz file
- [NEW] Fluent API: Flowsheet.WithMetadata sets the process type, the process description and the key compounds, reactants and products
- [NEW] Case Library: raw sugar mill (100 t/h of cane: diffuser, five-effect falling film evaporator, three-boiling pan house with the B and C sugars as seed, sugar dryer, bagasse boiler and back-pressure turbine; Sugar Solutions package)
- [NEW] Three-phase column stages: Three-phase stages (VLLE) field in the column editors (all, or ranges such as 18-26, 30); the solvers test the stage liquid for a split and use the K-values of the total liquid, and in dynamic mode the holdup of those stages is flashed with two liquids
- [NEW] Alcoholic Fermenter unit operation (Patreon, Premium+): cane must fermentation by yields, with sucrose inversion, ART consumption and shares to ethanol, glycerol, yeast, acetic acid, higher alcohols and lactic acid; wine, gas and heat removed outlets, fermentation yield and a chart of the sugar destination
- [NEW] Isoamyl alcohol (3-methyl-1-butanol) in the additional compounds folder
- [NEW] ChemSep column profiles: Column Profiles button in the CAPE-OPEN editor (Classic and Cross-Platform) with the temperature, pressure, flows, compositions and K-values of each stage of a ChemSep column; GetChemSepProfiles, ToCsv and GetChemSepFile for scripts
- [NEW] Operator Training: quasi-steady column, a rigorous column solved again in the background while the plant runs, with the reboiler on a heating valve, a condenser limited by its coolant temperature and a sump level
- [NEW] Operator Training: flow-through exchanger (effectiveness-NTU, two process streams or a utility) and refrigeration package whose evaporating temperature rises when the load passes the capacity of the compressors running
- [NEW] Operator Training: vapor pressure analyzer on a product stream, with one result per analyzer cycle
- [NEW] Operator Training: leaner feed gas, reboiler heating medium loss and refrigeration compressor trip malfunctions
- [NEW] Operator Training: field bypass of a failed or stuck control valve, opened from the valve faceplate
- [NEW] Operator Training: exercise objectives watched from a set time
- [NEW] AI Assistant: each question carries what DWSIM shows (the selected objects, the open editor and its tab, the tool window and the objects that failed in the last run)
- [NEW] AI Assistant: suggestion badges above the text box that follow the task in DWSIM, with red badges for failed objects, favorites per context, the most used first and next-step buttons at the end of the answers
- [NEW] Ask the DWSIM Assistant from the right-click menu of the log and of an object that failed
- [NEW] Fire water networks in the Pipe Network (Patreon, Premium+; Tools > Fire Protection in the network designer): fire outlets (hydrants, hose reels, monitors, spray nozzles, sprinklers, foam chambers) and foam proportioners; requirement profiles of the Brazilian state fire codes (São Paulo 2011, 2019 and 2025 and the other states), NBR 13714 and NFPA, chosen for each zone and compared with a second profile; protected tanks, spheres and vessels; fire scenarios with the most unfavourable hydrant search and the valve, pump and low reserve contingencies; verification against the profiles with a calculation report in Portuguese or English; hydrant flow tests with the Hazen-Williams C calibration, pump tests and an upgrade study; fire pump pressure switches and reserve draining in dynamic runs; plant positions from a DXF or DWG arrangement, isometrics, spreadsheet or EPANET coordinates; hose reach check along the hose path; Documents tab with the simplified P&ID, hydrant plan, line isometrics, data sheets, line list and take-off, 3D (STEP) and IFC4 models, numbered as one document set with a drawing list (drawings need the CAD Tools extension); water hammer by the method of characteristics (pump trips and starts, outlets and valves closing and opening, column separation, pumps in four quadrants, air vessels, air valves and relief valves) with generated cases and envelope checks against each pipe's allowable pressure
- [NEW] Pipe Network: EPANET import and export, and import of trench tables from CSV and XLSX spreadsheets
- [NEW] User Guide: Fire Water Networks section in the Pipe Network part, with the plant geometry, the hose reach, the drawings and water hammer
- [NEW] Sample: Pipe Network - Fire Water Network (ring main with hydrants, jockey, main and standby fire pumps and a tank park with cooling rings and foam, placed on the plant for the drawings, with four water hammer cases)
- [NEW] Tutorials: six pipe network tutorials in English and Portuguese (water distribution, gas gathering with a compressor, flare and relief network, fire water network, the fire water network on the plant with its documents, water hammer), each with a Python script and a saved flowsheet
- [NEW] Kraft Liquors property package (Patreon, Premium): wood, pulp, white, green and black liquors, lime and lime mud; dissolved solids lumped by their dry solids, boiling point rise (eucalyptus or generic), enthalpy with the heat of dilution, density, viscosity, thermal conductivity and surface tension of black liquor
- [NEW] Additional compounds with the tag Pulp: cellulose, xylan, glucomannan, hardwood and softwood lignin, wood extractives and acetyl groups, sodium lignates, isosaccharinates, lactate and tall oil soap, sodium sulfide, calcium oxide, dissolved chlorine dioxide and dissolved lignins
- [NEW] Pulp Stream Analysis (Patreon, Premium; Utilities): consistency, dry solids, TTA, AA, EA, sulfidity, causticity, reduction, heating value, boiling point rise and kappa number of a stream; sets chips, pulp and liquors from the quantities of a mill
- [NEW] Kraft Digester unit operation (Patreon, Premium): continuous digester with impregnation, cooking and wash zones, three-phase delignification and carbohydrate losses, target kappa or H-factor, yield, black liquor and heat duty
- [NEW] Pulp Washer unit operation (Patreon, Premium): brown stock and bleach plant washing with the Nordén efficiency (E10) and typical values for diffusers, presses, filters and drum displacers
- [NEW] Bleaching Stage unit operation (Patreon, Premium): chlorine dioxide (D) and oxygen (O) stages with published kinetics for eucalyptus pulp
- [NEW] Evaporator Train unit operation (Patreon, Premium): multiple-effect black liquor evaporator, backward or forward feed, steam for a strong liquor dry solids or dry solids for a given steam, boiling point rise and temperature difference of each effect
- [NEW] Recovery Boiler unit operation (Patreon, Premium): black liquor combustion, smelt at the reduction efficiency, steam from the feedwater by the heat loss method, optional dissolving tank to green liquor
- [NEW] Causticizer and Lime Kiln unit operations (Patreon, Premium): slaking and causticizing to the equilibrium less an approach, lime as given or adjusted; lime mud calcination with the fuel flow that closes the heat balance
- [NEW] User Guide: Pulp and Paper part (Kraft Liquors package, Pulp Stream Analysis and the kraft mill unit operations)
- [NEW] Case Library: bleached eucalyptus kraft mill (about 1460 ADt/d, digester to dried pulp, oxygen and chlorine dioxide bleaching, evaporators, recovery boiler, causticizing and lime kiln with the white liquor and lime loops closed)
- [NEW] Tutorial: kraft pulping and chemical recovery, in English and Portuguese, with a Python script and a saved flowsheet
- [NEW] Bayer Liquors property package (Patreon, Premium): caustic aluminate liquors with their impurities, bauxite minerals, red mud, hydrate and alumina; density, heat capacity, heats of solution, boiling point elevation (Dewey) and gibbsite (Rosenberg-Healy) and oxalate solubilities
- [NEW] Additional compounds with the tag Bayer: boehmite, gamma alumina, corundum, hematite, goethite, kaolinite, quartz, anatase, desilication product, sodium aluminate, sodium oxalate and tricalcium aluminate
- [NEW] Bayer Stream Analysis (Patreon, Premium; Utilities): C, A, S, A/C, C/S, equilibrium alumina, supersaturation, solids and oxide analysis of a stream; sets liquors, bauxites and slurries from the quantities of a refinery
- [NEW] Bauxite Digester unit operation (Patreon, Premium): low-temperature digestion of gibbsitic bauxite, desilication product with its soda and alumina losses, extraction and heat duty
- [NEW] Mud Settler and Mud Washer Train unit operations (Patreon, Premium): red mud settling and counter-current washing with underflow solids and mixing efficiency, soda and alumina losses
- [NEW] Precipitator Train unit operation (Patreon, Premium): gibbsite precipitation on seed with the White-Bateman growth rate, agglomeration, cooling profile and liquor productivity
- [NEW] Hydrate Calciner unit operation (Patreon, Premium): calcination to smelter-grade alumina with LOI and alpha fraction, fuel flow from the heat balance and product cooler duty
- [NEW] Liquor Evaporator unit operation (Patreon, Premium): multiple-effect evaporation of Bayer spent liquor with the boiling point elevation and heats of dilution of the package, steam for a target caustic
- [NEW] Bayer Causticizer and Oxalate Removal unit operations (Patreon, Premium): causticization with lime efficiency and tricalcium aluminate, lime for a target C/S; sodium oxalate crystallization to the apparent solubility
- [NEW] User Guide: Alumina part (Bayer Liquors package, Bayer Stream Analysis and the alumina unit operations)
- [NEW] Case Library: gibbsitic bauxite alumina refinery (about 0.95 Mt/y, digestion to calcined alumina with the liquor loop closed)
- [NEW] Tutorial: Bayer alumina, in English and Portuguese, with a Python script and a saved flowsheet
- [NEW] Object palette: a search box, buttons that filter it by industry, and a badge with the Patreon level (L1, L2, L3) on the icons of Patreon unit operations
- [NEW] Simulation wizard: a Process Type step that sets the simulation up for one of 28 typical processes, can build a starting flowsheet for 18 of them, and opens ready-made simulations from the samples and the Case Library
- [NEW] Pipe Network designer: block palette grouped in sections that open and close (two columns in the Classic interface), rotation and flip of the blocks, and straight or orthogonal connection lines
- [NEW] Flowsheet pictures for the 10.3 and refining unit operations, with the ports on the drawing; new icons for the logical blocks, the Extension Pack blocks and the Pipe Network block; new pictures for the controllers, adjusts, specifications, recycles, gauges, inputs and switches in the three drawing modes, with the values on the dial, screen or sight glass
- [NEW] TEA and LCA of the 10.3 unit operations: the Contact Dryer, Alcoholic Fermenter, kraft mill and Bayer refinery blocks are sized and priced from their results and add their utilities and emissions to the inventory; the Lyophilizer, Recovery Boiler, Lime Kiln and Hydrate Calciner are listed with their size for an override price
- [NEW] CAD Tools: Plant layout setting of the 3D model: Compact (the default; the columns and rows of the flowsheet packed together, and trains of identical equipment as a matrix), Medium (room for access) or Sparse (the flowsheet drawing scaled up)
- [NEW] Markdown text block (Insert > Markdown Text): headings, emphasis, lists, task lists, quotes, code, rules and tables, wraps at the block width, shows Watch panel values ({1:V} {1:U}); Classic editor with a live preview drawn like the flowsheet, Cross-Platform editor panel with formatting buttons
- [NEW] Heater and Cooler: outlet vapor fraction on a mass basis, with a mol/mol or kg/kg selector next to the field
- [NEW] Fire Protection: PIPENET Standard project import (the .sdf file with its .slf library)
- [NEW] Fire Protection: Amazonas fire requirement profile (BR-AM-2019, CBMAM)
- [CHG] Flowsheet Check: warns when the streams of one fluid around a unit use different property packages
- [CHG] Fail-safe flash with solids: a warning in the log names the stream, the specification and the original error
- [CHG] Windows installers of final releases are signed with a code signing certificate
- [CHG] Naphtali-Sandholm column solver: the bubble point pass that prepares its estimates solves the column once and leaves a composition or stream ratio specification to the Newton iteration; it used to search for the reflux or bottoms rate that met it, which could take longer than the solve itself
- [CHG] Welcome screen (Classic): a click on an item of the lists selects it and shows its details, a double-click opens it
- [CHG] Recycle editor (Classic): an Acceleration list sets None, Wegstein, Dominant Eigenvalue or Global Broyden
- [CHG] Samples and Case Library cases: process type, description, key compounds, reactants and products, and a picture of the flowsheet in the samples
- [CHG] PH flash, fast mode: near a boiling point it takes about half the PT flashes, with the same result (a cane juice heater: 21 against 41)
- [CHG] ADM1 Full Parameters window (cross-platform interface): every parameter group with the on/off options and the solver settings, a description of each parameter, and load and save of JSON parameter sets (the BSM2, swine manure and thermophilic sets open from the Samples folder)
- [CHG] Naphtali-Sandholm column solver: each Newton step is solved by stage blocks; an ethanol column of about 70 stages with 16 compounds solves in 73 s, where it took more than 5 minutes
- [CHG] Operator Training: a valve's flow is carried back through recycle blocks and flow-through exchangers to the holdup it draws from
- [CHG] Operator Training: the numbers in the panels, faceplates, HMI views, alarm summary, interlocks, instructor station and server logs use JetBrains Mono, a monospaced font that comes with the extension
- [CHG] Pipe Network designer: the flow arrows follow the direction of the solved flow
- [CHG] Object palette: Patreon, refining and bioprocess unit operations moved from the Premium, Refining and Biochemical groups to the groups of their function
- [CHG] Pipe Network designer: own icons for the relief device, choke, pressure control valve, ESP, gas lift, reservoir, separator and water pipe, with the ports on the nozzles of the drawing
- [CHG] TEA: a heater is billed as LP, MP or HP steam or fuel gas from its outlet temperature, and a cooler as cooling water, chilled water or refrigeration
- [CHG] LCA: exhaust gases (flue gas, vents) are left out of the default functional unit
- [CHG] Classic: the Tools, Utilities and Optimization menus are sorted alphabetically
- [CHG] CAD Tools: a unit operation without its own 3D model is drawn from the dimensions it publishes (horizontal drum, flat tank, box or vertical vessel, or a train of identical bodies) and gets a general arrangement drawing; the 10.3 pharmaceutical, ethanol, pulp and alumina unit operations publish dimensions estimated from their process variables
- [CHG] Flowsheet: a connection line that would cross the icon of another stream or unit operation goes around it, on the shortest orthogonal route with the fewest bends
- [CHG] Flowsheet: the lines of the controllers, adjusts, specifications, gauges, inputs and switches leave the side of the block that faces the object and reach the middle of the object's facing side, and go around the icons of other objects
- [CHG] Samples: descriptions in Markdown text blocks, tables of the feed, product and energy streams, and profile charts of columns, reactors, pipes and exchangers
- [CHG] New flowsheet and palette pictures for the fired heater, the Operator Training process models and the Gibbs Reactor (Reaktoro); new photos for the hydroelectric turbine, chiller and ion exchange; black and white pictures for the chiller and the advanced shell-and-tube exchanger
- [FIX] Pipe Segment and Pipe Network with Beggs and Brill: the two-phase friction factor used the wrong branch of the correlation in part of its range, with friction about 3.4 times too high in one band and jumps near another
- [FIX] Pipe Network: the nodal solver could not raise its damping factor again once it fell below 0.3 and ran to the iteration limit
- [FIX] Excess enthalpy of NRTL, UNIQUAC, UNIFAC, Modified UNIFAC, NIST-MFAC and Wilson (Excess and Experimental Liquid + Excess modes) was too large where the activity coefficients are far from one
- [FIX] Liquid viscosity: a compound above its critical temperature without a Henry's constant stopped the calculation with an error
- [FIX] Enthalpy and entropy of fusion away from the melting point used the solid heat capacity alone; the enthalpy of fusion could turn negative and PH flashes with solids landed on wrong temperatures
- [FIX] Solid-liquid-vapor PT flash could stop at a wrong vapor fraction; the mixture entropy left out the solid phase
- [FIX] Solid-liquid-vapor PT flash ran to its iteration limit over a narrow temperature range where the solvent boils with solid present
- [FIX] PH flash with solids: a partially vaporized mixture lost its solid phase in the final state and came out at a wrong temperature
- [FIX] Solid-liquid flash ran to its iteration limit where the activity coefficient model is close to a liquid-liquid split
- [FIX] Activity coefficient and ideal packages: a compound dissolved in a liquid below its own melting point took the vapor pressure of the solid, which made it less volatile than it is (water in cold methanol or glycol solutions, for example)
- [FIX] Solid fraction flash in solid solution mode read the specification as a liquid fraction and crashed with three or more compounds
- [FIX] Sulfur and Iodine (ChEDL): the extra elements uS and uI broke the element matrix of the Gibbs reactor; the vapor pressure curve of Sulfur was unusable
- [FIX] Fusion data of salicylic, adipic, citric and ascorbic acid
- [FIX] Joback estimation from a structure skipped 22 of the 41 groups without a message
- [FIX] Flowsheet Check listed objects on a package other than the first as solved with another property package right after opening a file
- [FIX] Spreadsheet: formulas referring to a worksheet stored later in the file were lost when the flowsheet was opened
- [FIX] Scripts: the ideal gas heat capacity of a ChEDL compound requested with the compound object was 1000 times the molar mass too small
- [FIX] Filter: a feed whose solid compounds don't have a solid density gave a filter area that was not a number; the block now stops with a message that names the compounds
- [FIX] Bubble and dew point of a mixture with one compound above 99.999 mol %: the K-values returned were those of the starting temperature or of the estimates, so a column stage of nearly pure water could keep K = 0.78 for water and the bubble point column solver stopped on a profile that did not close the mass balance
- [FIX] Bubble point (Wang-Henke) column solver: with a distillate rate at the condenser, in moles or in mass, and a boil-up ratio, composition, recovery or temperature specification at the reboiler, the solver searched for the bottoms rate, which the distillate rate already fixes, and could run without finishing; it now searches for the reflux ratio, also with side draws or a partial condenser
- [FIX] Naphtali-Sandholm column solver: with a total condenser, a column whose reflux had to move far from the estimates could run without finishing (benzene and toluene with a distillate rate and a boil-up ratio); the balance of the condenser stage is now linear in the solver variables
- [FIX] Bubble and dew pressure at a given temperature, and the saturation flashes of the Nested Loops (second version) and Nested Loops (SLE) algorithms: with one compound above 99.999 mol % they returned K-values that didn't belong to the result (0.46 for water at its boiling point)
- [FIX] Distillation and absorption columns with a property package that handles solids in the default flash: the column stopped with an index out of range error while preparing its estimates when a solid was present at the feed conditions
- [FIX] Default flash with solids, mixtures of an alcohol and a hydrocarbon: a liquid supersaturated in a solid could come out without the solid (a slurry returned as a clear liquid), and a wet cake under vacuum without vapor
- [FIX] Default flash with solids, mixtures with a compound without a vapor pressure correlation (a biomass compound, a sugar or an acid of the food properties database): as soon as another compound passed its saturation, the whole mixture, water included, was returned as a solid
- [FIX] Naphtali-Sandholm column solver with a partial condenser: the column takes its vapor product at the rate set on it and solves for the liquid distillate; with a product rate or a reflux ratio at the condenser it stopped with "Error evaluating error functions"
- [FIX] Naphtali-Sandholm column solver: a column with a side draw at a set rate, a distillate rate and a boil-up ratio could run without finishing; the line search now accepts a step that reduces the residual measured with each equation on its own scale
- [FIX] Columns with a reflux ratio and a boil-up ratio: the starting distillate rate was half of the feed whatever the two ratios; it now comes from the two ratios, and an ethanol and water column that took 38 s with Naphtali-Sandholm and more than 90 s with the bubble point solver takes 3 s and 6 s
- [FIX] Cake Filter: a feed without solids stopped the filter with an invalid composition error; the filtrate is now the feed and the cake stream is empty
- [FIX] Cake Filter: a trace of vapor in the feed, under 0.1 % of its mass (a dissolved gas at its bubble point), stopped the filter; it now leaves with the filtrate
- [FIX] Bio Reactor in Batch and Fed-Batch modes: the outlet was the feed scaled to the reactor volume over the batch duration, so its mass flow differed from the inlet whenever the two didn't match; the outlet now keeps the mass flow of the inlet and a warning reports the mismatch
- [FIX] Material streams without flow that hold a solid phase: the overall enthalpy came out invalid, and the unit operation that received the stream stopped
- [FIX] Gas-Liquid Separator: with inlets without flow it stopped with an undefined composition; it now takes the composition and conditions of its inlets and returns empty products
- [FIX] Pipe Segment, Beggs and Brill: the liquid velocity number carried the acceleration of gravity twice, so the liquid holdup and the static pressure drop of inclined two-phase pipes were wrong; horizontal pipes don't change
- [FIX] Fusion data of sucrose, glucose and fructose: melting points and enthalpies of fusion were far off
- [FIX] Solid-liquid flash: activity coefficients that grow fast with composition made the flash end as all liquid or oscillate
- [FIX] Flash with forced solids: the liquid was left out of equilibrium with the vapor after crystallizing (a sugar syrup boiled at 0.2 bar came out 4.7 K above its boiling point)
- [FIX] Solid-liquid-vapor PT flash a few kelvin above the bubble point could end as all liquid (a cane juice at Bx 15 heated to 103 °C at 1 atm)
- [FIX] Entropy of NRTL, UNIQUAC, UNIFAC, Modified UNIFAC, NIST-MFAC, Wilson, Raoult's Law, Electrolyte Ideal, LIQUAC, Reaktoro and the experimental liquid option of Peng-Robinson and Soave-Redlich-Kwong didn't follow the enthalpy (a steam turbine on NRTL gave 16.0 MW where the steam tables give 5.3 MW)
- [FIX] Sour Water: the vapor entropy didn't change with pressure, so compressors, expanders and PS flashes didn't have an isentropic path
- [FIX] Valve with a large pressure drop: the first estimate of the outlet temperature could reach thousands of kelvin and the flash failed
- [FIX] Flowsheet solver: a large flowsheet without loops could stop with a message about an infinite loop
- [FIX] Falling Film Evaporator: the concentrated liquid lost the crystals formed in the evaporator, and each profile point cost a full PH flash (an evaporator effect took 7.5 s, now 1.5 s)
- [FIX] Solid-liquid-vapor flash in concentrated solutions of nonvolatile solutes oscillated or failed and fell back to the ideal flash, which loses the crystals (a sugar syrup at Bx 65 and 0.2 bar between 64 and 72 °C)
- [FIX] UNIFAC-LL: the liquid-liquid parameters landed on the wrong group pairs, so water came out miscible with toluene, 1-butanol, ethyl acetate, methyl ethyl ketone and aniline
- [FIX] Sour Water: the PS and PH flashes of pure water returned saturated vapor where the answer is wet steam
- [FIX] Heat Exchanger: with both inlets at the same temperature (an evaporator effect heated by vapor) it transferred no heat; an outlet vapor fraction that needs heat from the cold side stops with a message
- [FIX] Conversion, Equilibrium and Gibbs reactors: with two liquid phases in the product, the liquid outlet lost the compounds of the second liquid
- [FIX] Biomass compounds: the heat capacity was 114 to 2500 times too small
- [FIX] Scripts and Fluent API: a property package set on a material stream through the generic object didn't reach the stream
- [FIX] Biodiesel Production sample: stream M2 came out as vapor and liquid where it is two liquids; the sample uses the vapor-liquid-liquid flash
- [FIX] Advanced Heat Exchanger with a gas or vapor stream: an all-vapor side took the properties of an absent liquid (shell pressure drop near 46 MPa, tube coefficient near 1e27), steam condensing in the tubes was treated as vapor, and Simulation mode put the pressure drops on the wrong sides with the cold fluid in the shell
- [FIX] AI Assistant settings: the General and Ollama tabs list every model installed in Ollama, mark the models without tool calling, show why Ollama can't be reached, and the GPU shown is the one of this computer
- [FIX] Advanced Heat Exchanger in counter-current flow: the cold fluid was marched from the wrong end, so the exchanger behaved almost as co-current and transferred too little heat (808 kW instead of about 927 kW in a water/water case)
- [FIX] Advanced Heat Exchanger Design mode: the required duty came from the inlet heat capacity and missed the outlet temperature spec, and the maximum shell-side pressure drop wasn't enforced; the baffle spacing is widened and tubes are added to meet it
- [FIX] Advanced Heat Exchanger overall coefficient: the Rating results applied the correction factor of a 1-2 exchanger to a pure counter-current profile and read about 25 % high; the Fouling Factor mode took the duty from the inlet heat capacity and gave its outlets the duty of its internal clean rating
- [FIX] Advanced Heat Exchanger with more than one tube pass: the Rating mode computed a single tube stream, as in a pure counter-current or co-current exchanger; each pass is now computed in its own direction along the shell (858 kW instead of 930 kW in a water/water case with 2 passes, within 0.4 % of a 1-2 shell), and Design warns when more tubes no longer add duty
- [FIX] Advanced Heat Exchanger with shells in series: the rating computed a single shell; the shells are now computed in series, each with its tube passes, with the area and the pressure drops of every shell, and the Simulation mode uses the matching correction factor
- [FIX] Scripts and MCP server: compound names are matched ignoring case when the exact name isn't found (n-butane adds N-butane); the MCP server lists each compound once and returns the stored names
- [FIX] Anaerobic Digester (ADM1 Full and ADM1-S): the ammonia and the ammonium of the feed stream were ignored and only Sin_IN counted, so a high-ammonia slurry didn't show inhibition; the new Inorganic N from Feed option adds them (the ammonium with its bicarbonate) and the digestate leaves with the ammonia nitrogen of the reactor; Feed Alkalinity is shown in both editors
- [FIX] Anaerobic Digester: ADM1 parameters changed after the first calculation (cross-platform parameter window, scripts, MCP server) were replaced by the saved copy and didn't change the results
- [FIX] Dynamic valve: an inlet that didn't pass any flow on one step left the valve shut on every following step
- [FIX] Dynamic pump: an inlet left without flow gave the outlet an undefined pressure and stopped the run
- [FIX] Pipe Network without any outlet stream on the flowsheet (every outlet to the atmosphere): the flowsheet solver did not calculate it, in steady state or in dynamics
- [FIX] Pipe Network with every outlet shut: numerical noise at zero flow stopped the solve with a reversed flow error at the reservoir
- [FIX] Pipe Network: the gas left a compressor block at its inlet temperature; the compressor now adds the heat of compression with its efficiency, like the Compressor unit operation
- [FIX] Flare networks: a knockout drum sized by the tool could fail its own velocity check by a rounding difference
- [FIX] Solid salts of the electrolyte database had zero sensible heat, and compounds solid at 25 C lost their enthalpy of fusion (Na2SO4 23.6, Na2CO3 29.7, CaCO3 53.1 kJ/mol too low)
- [FIX] Falling Film Evaporator in vapor fraction mode: a feed that already boiled above the outlet specification gave an outlet without vapor and no message; it now stops with a message
- [FIX] Reactor editors (Classic): the energy stream of a conversion reactor connected to its inlet energy port wasn't shown, and choosing another energy stream for an equilibrium or Gibbs reactor stopped with an error
- [FIX] LCA: the duty of a Cooler counted as heating, heat exchangers and pipes counted as utilities, and an Expander counted as electricity used
- [FIX] Classic: an empty status bar sat above the supporter benefits bar when there was no Patreon key
- [FIX] An object added or pasted with the tag of an existing object kept the same tag when that tag had no digits
- [FIX] HTML text blocks showed plain text without the formatting of the HTML; they now show headings, bold, italic, lists and tables, and the editors convert them to Markdown blocks
- [FIX] Connection editors: after a simulation was opened, inlet ports with a stream showed an internal identifier instead of their name
- [FIX] Cross-Platform: option buttons used a larger font than the check boxes and the rest of the window
- [FIX] Cross-Platform: the text of multi-line text boxes sat in the middle of the box instead of at the top
- [FIX] Flowsheet: rotated objects placed their ports as if mirrored, and flipped objects kept the line direction at their ports
- [FIX] Forced solid without a melting point: the solid enthalpy from Cp gave an infinite entropy and stopped the flowsheet
- [FIX] Fire network at rest held by a jockey pump stopped with an error about a supply running backwards
- [FIX] Fire pump pressure switch with a separate check valve read the pressure before the valve in dynamic runs
- [FIX] Pipe Network node without a composition after loading solved with wrong pressures
- [FIX] Offline help: the chapters on pulp and paper, alumina, the Contact Dryer and the Lyophilizer were missing
- [FIX] API documentation links of the script editors point to dwsim.org/help/api

Version 10.2.16

- [NEW] MCP server for the Patreon Edition on Linux: the dwsim-patreon-mcp package (x64 and ARM64) installs over dwsim-mcp, and the membership key in /etc/dwsim-mcp/dwsim-mcp.conf (DWSIM_LICENSE_KEY) or --license-key unlocks the Patreon property packages and unit operations
- [NEW] Flowsheet from a DEXPI model (CAD Tools > Import Flowsheet from Drawing): a DEXPI 2.0, 2.0.1 or Proteus .xml file is read without the AI Assistant; a process model gives the equipment, the streams with conditions and compositions, the equipment data and the control loops, with compounds found by CAS number when their name is not in the database, a P&ID model the equipment with its design data, valves, piping with line numbers, nozzle heights and the control loops as inactive PID controllers; several files are read as one plant (P&ID sheets joined at their off-page connectors, a process model giving its stream data by tag); the solved streams are checked against the design pressure and temperature of the equipment; relief valves come with their set pressure; the model's diagram shows with the items marked; read by dwsim-dexpi, a free program with its own download, which the wizard points to when it is missing
- [NEW] DEXPI export (CAD Tools > Export DEXPI Process Model): the flowsheet as a DEXPI 2.0.1 process model, with the unit operations, the streams with conditions, compositions and the vapor, liquid and solid phases, the equipment data, the energy streams, the PID controllers and gauges, and the layout as the diagram; CadExport.ExportDexpi for scripts
- [NEW] Update from a new revision (CAD Tools > Import Flowsheet from Drawing, last page): the items and streams with the tags of the drawing or DEXPI model are brought up to date, feeds and specifications, and nothing new is created; UpdateFromDrawing for scripts
- [NEW] DEXPI P&ID export (CAD Tools > Export DEXPI P&ID Model): the P&ID of the flowsheet as a DEXPI 2.0.1 plant model, with equipment and nozzles, valves, lines with numbers and sizes, off-page connectors, instruments with their loops and actuators, design data and the diagram; CadExport.ExportDexpiPid for scripts
- [NEW] Pipe segments for the sized lines of an imported P&ID (CAD Tools > Import Flowsheet from Drawing, last page): a Pipe Segment per line whose number gives its size, a straight 10 m run with the diameters of the size
- [NEW] User Guide: a DEXPI Models section in the CAD Tools part
- [NEW] Import of simulations from other process simulators (Patreon; File > Import Flowsheets from Other Process Simulators, or Import from Other Simulators on the welcome screen): a wizard reads Aspen Plus (.bkp), Aspen HYSYS (.xml), AVEVA Process Simulation (.simx), COCO (.fsd) and PRO/II (.prz, .inp) cases, shows every conversion decision, then builds and solves the flowsheet and compares it with the source results
- [NEW] User Guide: an Importing Simulations from Other Process Simulators part
- [CHG] Drawing import: a relief valve ticked for building becomes a Relief Valve object, with its set pressure from a DEXPI model
- [CHG] CAD Tools: a stream named after a line number (a flowsheet built from a P&ID) keeps that number in the drawings, the line list and the DEXPI P&ID model
- [CHG] K-values: the liquid and vapor fugacity coefficients are calculated in parallel only for packages whose calculation takes over 0.1 ms, so the cubic and activity coefficient packages don't wait on parallel tasks anymore (Biodiesel Production in the equation-oriented solver: 35.4 to 32.8 s)
- [CHG] Equation-oriented solver (Patreon): each column starts its own solver at the profiles the system converged to when the results are written (Extractive Distillation: 42 to 1.2 s)
- [CHG] Equation-oriented solver (Patreon): the Newton step is solved on the sparse matrix in both interfaces (1576 equations: 6 to 0.04 s)
- [CHG] Equation-oriented solver (Patreon): the derivatives of rigorous columns solved by their own solver are shared among four copies of the flowsheet (Biodiesel Production: 43 to 35 s)
- [CHG] Equation-oriented solver (Patreon): the log gives the time of each part of the solve, the slowest blocks and why a column is solved by its own solver
- [CHG] TEA and LCA windows (Patreon) on the depressurization layout in both interfaces: inputs left with Load Case, Save Case and Run, results right with charts; cases in .dwtea and .dwlca files, LCA inputs saved with the flowsheet, sensitivity range and Monte Carlo settings in the TEA settings
- [FIX] Equation-oriented solver (Patreon): the same flowsheet could take a different number of iterations from one solve to the next on a busy computer
- [FIX] FluentAPI and MCP server in a Patreon Edition install: the Patreon property packages and unit operations were refused; License.ActivateWithKey validates the membership key
- [FIX] Flowsheets saved by an automation program with a version number below 5.0 reopened as files from before DWSIM 5 and loaded slowly
- [FIX] Distillation column with No reboiler and a feed on the bottom stage: Wang-Henke solved it with a hidden reboiler duty and failed the mass balance, and Naphtali-Sandholm diverged
- [FIX] Pipe Network: a network whose Simplex, BFGS, IPOPT or simplified Newton solver stopped above its tolerance wrote its outlets anyway; it now stops with an error that gives the reason
- [FIX] Flash with forced solids: when the rest of the mixture formed a liquid, the phases did not add up to the feed (a mixer of streams at 25 °C came out at 68.5 °C, a Gibbs reactor stopped with a flash error)
- [FIX] Carbon Combustion sample: solid carbon had wrong formation and fusion enthalpies, and the reactor needed 19,963 kW of heat to burn carbon; it now removes 787.8 kW
- [FIX] Carbon and Graphite (additional compounds): Carbon had the formation values of carbon gas, so burning it released about 995 kJ/mol instead of 393.5, and both had an enthalpy of fusion of 115 kJ/mol; both are now solid graphite with a heat capacity from the graphite tables, marked as solids
- [FIX] Solid enthalpy from the solid heat capacity: the sensible heat used the heat capacity at the final temperature times the temperature change; it is now integrated (graphite from 25 to 800 °C: 17.1 to 13.4 kJ/mol, tables 13.3)
- [FIX] Solid heat capacity and solid density of user compounds without a surface tension equation: a numbered equation was read as a constant equal to its number (Coal: 5 J/kmol/K at any temperature)
- [FIX] Compounds marked as solids or listed in the forced solids take their solid enthalpy from the solid heat capacity even when the solid enthalpy is calculated from the liquid (silicon dioxide in Raoult's Law at 25 °C: −93,630 to 0 kJ/kg); the other solids keep the liquid route
- [FIX] Flash with forced solids: compounds that crystallize from the liquid stayed in it (carbon next to forced silicon dioxide at 25 °C); they now join the solid phase
- [FIX] Solid-liquid equilibrium with an equation of state: the activity coefficient used the vapor pressure correlation as the pure-liquid reference (water with traces of H2S and HCl in Peng-Robinson did not freeze at −10 °C); the reference is now the pure liquid in the same model
- [FIX] TEA Monte Carlo analysis: the triangular distribution was sampled with a wrong formula and the NPV histogram had two peaks
- [FIX] TEA and LCA integration settings in the Cross-Platform interface were not kept when the dialog closed with OK
- [FIX] Cross-platform engine: a program that opened many flowsheets in turn (automation scripts, the MCP server) could stop with an error after a flowsheet with embedded files was dropped without being closed
- [FIX] Cross-Platform interface on Windows: the taskbar showed a generic icon in place of the DWSIM icon

Version 10.2.15

- [NEW] Flowsheet from a PFD or P&ID (CAD Tools > Import Flowsheet from Drawing, or Create New from PFD or P&ID on the start page): the AI Assistant reads the drawing (image, PDF, DXF or DWG) and a five-step wizard shows the reading over it for correction, the equipment, the lines with the stream table and the kind of process inferred from the drawing's text (property package, compounds and units), checks it (open line ends, nozzle counts, the table's mass balance, tags against the CAD text) and builds the flowsheet with the items where the drawing has them, feeds and specifications from the stream table, rigorous columns with each feed on its stage and a recycle on each loop, then solves it and compares it with the table; P&IDs are set straight first (relief, flare, drain and vent lines, fuel and air of fired heaters, junctions), and the simulation name, comments and metadata come from the drawing; the first page of the three imports shows the AI Assistant's model, a local model reads only after a second click, and a moving bar, the step and the time taken show while reading
- [NEW] Fit to the stream table (Patreon Edition): the drawing import fits compressor, expander and pump efficiencies and rigorous column reflux ratios to the stream table with the data reconciliation and the simultaneous solver
- [NEW] Pipe Segment from a piping isometric (CAD Tools > Import Pipe Segment from Piping Isometric): the route leg by leg with lengths and rises, elbows, bends, tees and valves as fittings, diameters and roughness from the size and the material, checked against the bill of materials and the elevations, into the chosen pipe segment or a new one
- [NEW] Equipment from its data sheet (CAD Tools > Set Equipment up from Data Sheet): pumps, compressors, expanders, shell and tube exchangers, vessels and control valves set up from the sheet, each change ticked against the value it replaces, the sheet checked against itself and the simulation's operating point, the outlet compared after solving, or a new item made with its streams
- [NEW] Flowsheet Appearance (right-click an empty area of the flowsheet): a background color, ready colors or a vertical gradient, and the grid, saved with the flowsheet; lines and text turn light on a dark background and dark on a light one
- [NEW] FluentAPI: the flowsheet's background, grid and layout lock, rectangles and formatted text, rotation, mirroring and proportions of annotations, and the three CAD imports (drawing, isometric, data sheet) from the document or a saved reading
- [CHG] Pipe Segment hydraulic profile editor: a new section takes the material and the diameters of the section before it
- [CHG] Edit Appearance window: names the kind of object; pictures keep their proportions, mirror and go back to their original size; formatted text takes a color, size and style; text rotates; in the classic interface a double click on a picture, text or rectangle opens it
- [FIX] PFD and P&ID export: lines on mirrored or turned items left from the wrong side of the symbol, and labels could land on an item's text
- [FIX] Data sheets: every valve showed Kv 100 m3/h, the default, and exchangers not in shell and tube rating got a tube count from the area alone that could not run in rating
- [FIX] AI Assistant: the model and API keys chosen in its settings were forgotten at each start, going back to the local Ollama model; they are now kept (keys encrypted on Windows)
- [FIX] Henry's constants of gases in water (Raoult's law and activity coefficient packages): gases dissolved too little in hot water (nitrogen 0.66 of the IAPWS G7-04 value at 72 °C, 0.09 at 200 °C); 14 gases now follow IAPWS G7-04 and the others use water's density at the temperature
- [FIX] Compounds without a Henry's constant, user compounds without a CAS number among them, got another compound's constant, which near their critical point made them far too volatile in the activity coefficient packages; they use their own vapor pressure
- [FIX] Cross-platform interface: an error in a window or editor, such as a connection refused in the Connections tab, closed the application; it goes to the flowsheet's log
- [FIX] Column stage efficiencies below 1: on Naphtali-Sandholm the reboiler settled above its bubble point and a lower efficiency made an absorber absorb more, and the bubble-point methods separated as if every stage were at equilibrium; both methods now apply the efficiency the same way
- [FIX] Cross-platform interface: the grid and snap to grid were not saved with the flowsheet

Version 10.2.14

- [NEW] 3D plant model (CAD Tools > Export 3D Plant Model): builds the flowsheet in SolidCraft, a free CAD program installed separately, with equipment sized from its data or its streams, 2:1 or torispherical heads, platforms and ladders on tall columns, control valves, hand valves, PSVs, transmitters and indicators with their tags, lines sized and run between flanged nozzles with elbows and over a pipe rack, rerouted around items and other lines, steel finishes, insulation with aluminium cladding on hot and cold lines, operating conditions as properties and 3D labels, a flow animation and a replay of the last dynamic run (levels, valve openings and line variables on gauges), units with no model of their own drawn from their dimensions; the model is saved next to the simulation as a SolidCraft design, a STEP file, a picture, a photorealistic rendering and a web page that shows the model in any browser, a line list, a material take-off with a pressure drop screening of each route and a clash list (lines through items, lines that meet, items that overlap) are written next to it, items moved or turned in SolidCraft keep their place on the next export (saved with the simulation, CAD Tools > Reset 3D Plant Layout to start over), CAD Tools > Update 3D Plant Model Data sends new operating data to the model open in SolidCraft without building it again, and the settings hold the SolidCraft folder and what the model draws (labels, animation, insulation, platforms, instruments, dynamic replay, rendering, rack height, item gap)
- [NEW] Process flow diagram (CAD Tools > Export Process Flow Diagram): draws the flowsheet in CADCraft, a free CAD program installed separately, with equipment symbols, the streams routed nozzle to nozzle, horizontal and vertical and clear of the items, with their numbers, a stream table in the flowsheet units and a title block in the ISO, ASME or Petrobras standard, saved as DXF, DWG, PDF and PNG
- [NEW] P&ID (CAD Tools > Export P&ID): draws the flowsheet in CADCraft with line numbers, ISA control loops (transmitters, controllers with their set points, signal lines and control valves), local indicators, relief valves with their set pressure, alarms, interlocks from switches, nozzle marks, utility lines and a legend sheet, saved as DXF, DWG, PDF and PNG
- [NEW] Equipment drawings (CAD Tools > Export Equipment Drawings): a general arrangement drawing of each vessel, column, tank, exchanger, pump and compressor in CADCraft, with front and plan views to scale, main dimensions, nozzle schedule and item data, saved as DXF, DWG, PDF and PNG
- [NEW] Piping isometrics (CAD Tools > Export Piping Isometrics): one CADCraft drawing per line of the 3D model, with leg lengths, elevations, end coordinates, line data, preliminary design conditions, numbered welds and spools and a bill of materials, saved as DXF, DWG, PDF and PNG
- [NEW] Data sheets (CAD Tools > Export Data Sheets): one CADCraft sheet per item of equipment, control loop and local indicator, with operating and process data, preliminary design conditions, materials, dimensions, nozzles, exchanger TEMA type and geometry, and control valve sizing, saved as DXF, DWG, PDF and PNG
- [NEW] Plot plan (CAD Tools > Export Plot Plan): the 3D model's equipment from above in CADCraft, with coordinates, pipe rack, access road, battery limit, north arrow and equipment location table, saved as DXF, DWG, PDF and PNG
- [NEW] CAD Tools menu: the 3D plant model and the CADCraft drawings move to a menu of their own; each item opens a dialog with the SolidCraft or CADCraft folder found (another can be chosen), the output folder or drawing file and the tool's options, including the resolution and samples of the rendered picture with the estimated render time; drawings an export would replace are listed first and can be moved to a Superseded folder; a progress window shows the step and can cancel the run; outputs are saved with the simulation; the equipment drawings, isometrics and data sheets can be made for chosen items or lines; DWG, PDF and PNG are optional; the isometrics and plot plan read the places moved in SolidCraft when the 3D model changed; fuller title block (project number, revision, status, people, department, area, logo); render views, any size and a quick preview; SolidCraft and CADCraft versions checked; 3D model lengths in the flowsheet units; Defaults button; CadExport for scripts
- [NEW] Export All Drawings (CAD Tools > Export All Drawings): the PFD, P&ID, equipment drawings, isometrics, data sheets and plot plan in one run, bound into one drawing set PDF with a drawing list and bookmarks
- [NEW] Peng-Robinson, SRK, PR78 and PR/LK editors (cross-platform interface): Estimate Missing and Estimate All buttons fill the kij matrix from the critical volumes (Chueh-Prausnitz), as the Estimate button of the classic editor
- [NEW] User Guide: a CAD Tools part on the 3D plant model and the CADCraft drawings, with examples from the biodiesel sample
- [CHG] Case Library: cases that need components of the Patreon Edition are marked "[needs DWSIM Patreon Edition]" in the open-source DWSIM, with the components named, and opening one warns first
- [FIX] Compound Creator (Windows interface): a row emptied with the Delete key stopped the regression with an error, and Shift+Del with several rows selected could remove the wrong rows; a right-click menu on the data tables deletes the selected rows or clears the table
- [FIX] Peng-Robinson / Lee-Kesler (PR/LK): the package was missing from the property package list of the cross-platform interface and of the automation interface
- [FIX] Case Library tab on the welcome screen: "Error loading case list" on networks where the GitHub API is limited or blocked; the list now comes from an index file, the last list is kept for when the network fails, and the tab says what failed

Version 10.2.13

- [NEW] Simultaneous flowsheet solver (Patreon): with Solver Strategy set to Simultaneous or Auto, every Recycle, Energy Recycle and Adjust is converged at once by a damped Newton method, starting from the solution saved with the file; a solve that does not converge goes back to the sequential solver, and the log names the variables that do not close when the specifications cannot fix a steady state
- [NEW] Gas-Liquid Separator: a third outlet draws the heavy liquid layer, with the Interface Level property in dynamic runs
- [NEW] Vessel and Tank: Initialize at Liquid Level starts a dynamic run with the inlet liquid up to the Liquid Level and vapour above it
- [NEW] Heater and Cooler: Incompressible Liquid Holdup keeps a liquid-full exchanger at the pressure the downstream valve needs in dynamic runs, instead of a volume flash
- [NEW] Operator Training: fan bank, amine contactor, amine regenerator and exchanger link process units
- [NEW] Operator Training: guided exercises with a briefing, a duration and hints given at a set time or on a condition, edited from the instructor station
- [NEW] Operator Training: running, stopped and tripped status lamps on machine symbols and faceplates
- [NEW] Design specifications (Patreon): properties brought to their targets by the simultaneous solver on every solve, without Adjust blocks, set in Flowsheet Analysis > Design Specifications, Optimization and Reconciliation and saved with the file
- [NEW] Flowsheet optimization (Patreon): maximize or minimize a weighted sum or an expression of flowsheet properties over feed and unit variables, with bounds and constraints, on the converged flowsheet
- [NEW] Data reconciliation (Patreon): plant measurements with their standard deviations reconciled against the converged flowsheet by moving feeds and unit parameters, with the chi-square test and the suspect measurement
- [NEW] Equation-oriented solver (Patreon): with Solve the flowsheet as one system of equations checked in the problem editor, the whole flowsheet is solved as one system by a damped Newton method on the units' own equations with analytic derivatives, distillation and absorption columns (total or partial condenser), the PFR, the pipe segment, all heat exchanger modes and most vessel modes included; units without equations, CAPE-OPEN columns among them, enter through their own calculation, and a solve that does not converge goes to the simultaneous solver
- [NEW] Asphaltenes (PC-SAFT) property package (Patreon): asphaltene precipitation from crude oils characterized from their SARA analysis, with the precipitate reported in the solid phase
- [NEW] Asphaltene Characterization, Asphaltene Envelope and Asphaltene Tuning tools (Patreon): oil characterization, onset pressures, gas injection, titration and fitting to measured onsets
- [NEW] Pipe Network flow assurance: asphaltene precipitated along the pipe and the margin to the onset pressure when its fluid uses the Asphaltenes (PC-SAFT) package
- [NEW] Sample flowsheet: Asphaltene Precipitation in a Choke
- [NEW] Custom compound order: a Custom (User-Defined) option in the simulation settings, with a Custom Order button that moves each compound up or down; streams, stream editors and reports follow it in both interfaces and the order is saved with the file
- [CHG] Case library, user guide and advanced tutorial: the column secondary specification example follows the corrected D86 curves
- [CHG] Dynamic simulation: steps skip the copy of the last solution, and on Windows the solver stays on the performance cores of the processor
- [CHG] Implicit Euler: at the end of a run the log says how many steps did not converge and what to change
- [CHG] Operator Training: a valve's flow is carried back through pumps, compressors and liquid-full exchangers to the holdup it draws from
- [CHG] Operator Training: backtrack states recorded every 30 s of simulated time, and the exercise report shown formatted
- [CHG] Orthogonal layout: controllers and instruments are placed next to the block they read or manipulate
- [CHG] CAPE-OPEN unit operations: a message box shown by the unit's solver (ChemSep) is closed by DWSIM and its text written to the log, so the calculation no longer waits for a click
- [CHG] Simultaneous adjust solver switch: the toolbar button and the F7 shortcut are removed from both interfaces; each Adjust's own setting decides
- [CHG] Sensitivity analysis and optimization panels (Windows interface): a study bar to add, duplicate, delete, import and export studies (.dwsens, .dwopt), edits kept at once, layout that follows the screen scaling
- [CHG] Splash screen: supporters with more than one name show the first name and the initials of the others
- [FIX] Distillation Curves: a compound present only as a trace (a heavy cut carried into a side draw) set the end of the TBP curve and moved the TBP and D86 95 % points by several degrees
- [FIX] Distillation Curves: the D86 curve applied the 90-95 % segment of API procedure 3A1.1 to the 90-100 % span of the TBP curve; the D86 95 % point now comes from the procedure and the end point is extrapolated from the 90-95 % slope
- [FIX] Three-phase PT flash: a two-phase start that did not converge returned an ideal estimate next to three-phase states
- [FIX] Three-phase flashes: a liquid-liquid result seeded the next PT flash, and the PV and TV flashes changed the liquid estimates passed to them
- [FIX] PH flash: kept iterating to its limit after the temperature step had shrunk to nothing
- [FIX] Dynamic column: with the implicit Euler and Runge-Kutta 4 methods the holdups were not restored between the solves of a step, so the column ran at twice the clock
- [FIX] Dynamic column: a column opened from a file stopped the first dynamic step with an error
- [FIX] Dynamic simulation: vessel first content from one inlet only, head added by stopped pumps, compressor power from the pressure rise over the suction density, inlet density lost between equilibrium calculations, no pressure passed on by a liquid-full holdup with no valve upstream
- [FIX] Operator Training: scenarios started from the schedule's initial state, PID bubbles showed ---, the set point box of a faceplate was empty when it opened
- [FIX] Convergence assistant: the status bar forced a memory collection at each refresh
- [FIX] Windows Patreon installer: the TensorFlow libraries were missing, so the neural network unit operation could not run
- [FIX] OTS aftercooler sample: the cooler duty and its controller follow the current sign convention
- [FIX] Peng-Robinson, PR78 and SRK: a file that listed an interaction parameter pair in both orders left two values for one pair, and the packages disagreed on the fugacities
- [FIX] Flowsheet solve: an energy stream on a material port of a unit stopped the mass and energy balance with an error after the solve, which was reported as failed
- [FIX] Heat Exchanger, Outlet Vapor Fraction 2: with inlet 1 as the hot side its outlet was flashed at the cold side pressure and the pressure drops of the two sides were swapped
- [FIX] Heat Exchanger, vapor fraction modes: with the load cut to the maximum heat exchange, mode 1 recalculated the outlet with inlet 1's flow and composition, and both modes took the heat loss from the vapor fraction side
- [FIX] CAPE-OPEN unit operations (cross-platform version): a unit with an integer parameter failed to load, and reading the default, bounds or units of a real parameter failed
- [FIX] Sensitivity analysis: a second varied property read from a flowsheet result took the object of the first one
- [FIX] Extractive Distillation sample: both bottoms fixed at 0.5 mol/s against a 0.9986 mol/s feed left the mass balance open; the bottoms are now set by a 1e-4 impurity
- [FIX] Seawater IAPWS-08: heaters, valves and vessels that boiled or flashed seawater stopped with a flash error; part of the water now evaporates and the brine concentrates, and vapour fraction specifications take the bubble point of the brine left
- [FIX] Seawater IAPWS-08: salinity, boiling point elevation (10 to 14 % high), vapour enthalpy and freezing point (+1.15 C at 35 g/kg) now follow IAPWS-08 and IAPWS-95
- [FIX] Distillation column, Naphtali-Sandholm: a subcooled total condenser put the distillate above its bubble point instead of below
- [FIX] Columns: with two feeds on the same stage only the last one reached the column
- [FIX] Pipe Segment: the first increment of each section lost its heat, so a pipe with few increments exchanged too little
- [FIX] Pipe Segment: solar radiation grew with the number of increments; it is now the irradiance on the projected area, as for vessels
- [FIX] Pipe Segment with the outlet temperature specified: the heat search could stop with a negative pressure on finely divided pipes
- [FIX] Flowsheet drawing: the connection lines of Specification, Adjust, Information Carrier and controller blocks pointed away from their objects when the block was flipped or rotated
- [FIX] MCP server: energy port 0 failed on a Heater, and a connection that did not attach returned no error
- [FIX] Distillation column: conversion to a complex dynamic column failed in the cross-platform interface, crashed the classic editor and left a column that gave wrong products; it now builds the condenser drum, a kettle reboiler, sized valves, level and pressure controllers and lays them out around the column
- [FIX] Distillation column, Newton-Raphson solver: the condenser equations were applied to columns without a condenser
- [FIX] Vessel in dynamic runs: heat taken out through the energy outlet was ignored
- [FIX] Recycle block in dynamic runs: a pressure set downstream did not reach the inlet stream
- [FIX] Colour Streams By: the legend was tiny on high resolution displays and in exported images
- [FIX] Welcome screen: the API reference link opened the old class library pages, and the lists did not fill their width
- [FIX] Create New Compound (cross-platform interface): the buttons did nothing from the welcome screen, the compound did not reach the simulation and its vapour pressure and ideal gas heat capacity came out zero; it now goes into the simulation or a user database, with the ideal gas heat capacity, formation properties and UNIFAC groups estimated from the SMILES
- [FIX] Reaction Finder: reactions were added with a heat of reaction of zero, so reactors left out the heat of reaction (methane burned in air in an adiabatic conversion reactor left at the feed temperature); the Finder now stores the heat of reaction, the Gibbs energy of reaction and the mass balance

Version 10.2.12

- [NEW] Distillation Curves utility: TBP, ASTM D86, D1160, D2887 and equilibrium flash vaporization curves of any stream, with the flash point, cold flow points, densities at 15 and 20 C, kinematic viscosities, API gravity, Watson K and calculated cetane index (ASTM D4737); every point and property can be used in the spreadsheet, sensitivity studies and column secondary specifications
- [NEW] Rigorous column: secondary specifications on product quality (a distillation curve point, flash point, density or any stream property of a product), each reached by moving the condenser specification, the reboiler specification or a side draw rate
- [NEW] Case library: straight-run distillate fractionation with the distillation curves of each product checked against Jet A-1 and EN 590, and the same column converged on the kerosene and diesel D86 95 % points
- [NEW] User guide, offline help and an advanced tutorial for the distillation curves and the column secondary specifications
- [NEW] Anaerobic digester: Saturate Biogas with Water option, the biogas leaves at its water dew point and the heat of vaporization goes to the duty
- [NEW] Pipe Network: a source can take its flow from the connected stream, so a flare fed by a splitter keeps the splitter's rate
- [NEW] MCP server: reaction tools for conversion and equilibrium reactions, reaction sets and the compounds of a Gibbs reactor
- [NEW] User guide and offline help: water-saturated biogas, metabolic heat of digestion, critical pressure of biomass compounds, network source fed by another unit and Spec blocks sharing an object
- [NEW] Cross-platform pipe segment: pressure profile in the results and a profiles window with a chart of any variable and a table of every increment
- [NEW] Divided-Wall Column (Plus, Level 2): wall in the middle, at the top or at the bottom, heat transfer through the wall, side draws, secondary specifications, shortcut design, wall split optimization, size, cost and life-cycle inventory
- [NEW] Divided-Wall Column samples and advanced tutorial
- [CHG] Each column lists only the external solvers that take it
- [CHG] Classic stream editor: the Attach Utility menu also offers Distillation Curves and Vessel Depressurization
- [CHG] Cross-platform tables and charts on the flowsheet: Copy Data to Clipboard, as in the Windows interface
- [CHG] Natural Gas Processing Unit sample: demethanizer loop tolerances of 1e-4 and up to 500 iterations
- [CHG] Anaerobic digester: default metabolic heat of -500 J/g COD for new digesters (was -3500)
- [CHG] Conversion, equilibrium and Gibbs reactors: calculation mode, conversions, extents and Gibbs energies available as read-only properties
- [FIX] Bubble-point column solver accepted wide-boiling columns whose stages were up to 1.5 % off their bubble points; the Natural Gas Processing Unit demethanizer now converges at -12.9 C in 3 s
- [FIX] ChemSep CAPE-OPEN package could fail to return the vapour thermal conductivity above atmospheric pressure
- [FIX] Petroleum cold flow utility: D86 and TBP 10 % temperatures always 0 in the Windows form, dynamic viscosities shown with a kinematic unit, and the stream left modified after the calculation
- [FIX] Pseudocomponents created from scripts had no viscosity data (a kerosene came out at 384 cSt)
- [FIX] A depressurization study attached to a stream on Windows was lost when the simulation was opened without the Windows interface
- [FIX] Offline help: links to sections, figures, tables and equations on other pages went nowhere and showed numbers that did not appear in the help
- [FIX] Immiscible water option: the water in the vapour stayed at its saturation value when the gas could take all of it, so the vapour fractions added up to more than 1 (a wet syngas compressor at 113 C and 2.3 kW against 162 C and 3.9 kW)
- [FIX] CAPE-OPEN packages whose liquid phase is not called "Liquid": wrong heat duty in a Cooler and other units using the package's flash
- [FIX] Biomass Compound Creator: a critical pressure of 3.2 bar made a slurry carrying the compound flash its water to vapour with Peng-Robinson; it now follows from the molar volume
- [FIX] Spec blocks: when two blocks read the same object, only the one created last ran
- [FIX] Sum Rates column solver ignored stage efficiencies below 1
- [FIX] Conversion reactor: two identical parallel reactions added the heat of conversions that cancelled out (-14.9 kW for a duty of -1.4 kW)
- [FIX] Gibbs reactor could return full conversion of the water-gas shift at 700 K, reported on Linux
- [FIX] Cross-platform tables: the text of a numeric cell was rewritten while typing
- [FIX] MCP server: a stream composition was applied as compound mass flows and replaced the total flow
- [FIX] MCP server: reactor results came back with internal codes as labels and without conversions or extents
- [FIX] Flowsheet spreadsheet: formulas and numbers were stored with the separators of the saving computer and could be misread on a computer with another decimal separator
- [FIX] Nested Loops bubble point discarded a converged answer and could return the other root, 80 K away for a CO2 liquid with dissolved hydrogen (issue 97, contributed by Jan Boshoff)
- [FIX] PT flash took a stream near its dew point as all vapour without checking the equation of state (issue 100)
- [FIX] Enthalpy flash accepted a narrow temperature bracket before reaching the enthalpy tolerance
- [FIX] CAPE-OPEN 1.0 packages: phase properties without the package's phase names, fugacity coefficients left at zero and the last listed property skipped
- [FIX] Cross-platform spreadsheet: Import Data wrote GETPROPVAL with ";" separators, blank on comma-separator computers and dropped on save (issue 101)
- [FIX] Cross-platform column editor: the top pressure set stage 1 only and the other stages stayed at 1 atm (issue 96)
- [FIX] Bubble-point column solver: bottoms rate search outside the feed with reboiler specifications, and the reboiler fraction of another compound reported
- [FIX] Naphtali-Sandholm: reboiler component fraction read on the wrong basis and feed recovery without the reboiler target
- [FIX] Liquid-liquid extractor counted the extract twice; the Liquid-Liquid Extraction and Biodiesel Production samples converge
- [FIX] Flowsheet unit operation could not find its sub-flowsheet when the simulation was opened from scripts
- [FIX] Cross-platform interface: CAPE-OPEN property packages and package managers could not be selected (issue 104)
- [FIX] Cross-platform Python Script: input variables could not be added, removed, renamed or edited (issue 103)
- [FIX] Cross-platform flowsheet: Delete, Backspace and Ctrl+C/V/A in an editor field also acted on flowsheet objects
- [FIX] DWSIM MCP Debian package failed to install with exit status 127 (issue 102)
- [FIX] Pipe wall material saved in another interface language stopped the calculation (invalid thermal conductivity expression) or was taken with zero roughness
- [FIX] Advanced Heat Exchanger: shell, tube, baffle, fouling, nozzle and kettle data were not saved and came back with their default values
- [FIX] Cross-platform unit operation editors: the dynamic properties (tank height, liquid level, ...) could not be set

Version 10.2.11

- [NEW] Ionic Liquids (PC-SAFT) property package: 29 ionic liquids as physical solvents for CO2, CH4, N2, H2, H2S and water, with parameters fitted to NIST ILThermo (density within 0.47 %, CO2 solubility within 10.4 %), 156 fitted binary pairs, user-defined ionic liquids, and the CO2 Removal with an Ionic Liquid sample
- [NEW] PC-SAFT: temperature-dependent binary interaction parameters (slope kij_T from their value at 298.15 K), entered in both editors and saved with the flowsheet
- [NEW] Electrolyte NRTL and Extended UNIQUAC: salts, hydrates and double salts precipitate and redissolve, with solubility reactions built from the electrolyte database; Extended UNIQUAC accepts salts in the compound list
- [NEW] Electrolyte database: bischofite, MgCl2.4H2O, epsomite, hexahydrite, kieserite, carnallite, glauberite, polyhalite, bloedite and kainite, from the Harvie-Moller-Weare solubility products
- [NEW] Electrolyte NRTL: excess enthalpy and entropy of the solution; the dielectric constant and density of water follow the temperature
- [NEW] Electrolyte packages: nitrogen, oxygen, argon, methane, ethane, hydrogen, helium, carbon monoxide and nitrous oxide dissolve by Henry's law (Sander 2015)
- [NEW] Electrolyte packages: calculation options and custom parameters saved with the flowsheet and shown in a Calculation Options section of the editors
- [NEW] Relief valve: steady-state API 520 rating and sizing (with the API 526 letter) for gas, liquid with viscosity correction and two-phase flow by the omega method
- [NEW] Spreadsheet unit operation calculates .xlsx and .xlsm files with a built-in engine, without Excel
- [NEW] Recycle: mass flow tolerance relative to the recycled flow
- [NEW] Orifice plate: Chisholm two-phase multiplier with slip
- [NEW] CSTR: "Mixture Reactions Use Headspace" chooses whether mixture-phase reactions in a single-outlet reactor use the liquid volume alone or the volume plus headspace
- [NEW] MPC controller: Dynamic Matrix Control from first-order or integrating step-response models, with measured disturbances as feedforward
- [NEW] PID controller: series form, setpoint weight on the derivative, lead time on the feedforward and manipulated variable span
- [NEW] Pipe Network: Arrange Diagram (Orthogonal, Minimum Area) draws the network with straight runs and the smallest area
- [NEW] Reverse osmosis and precipitation reactor: pump power and duty through energy streams
- [NEW] Advanced heat exchanger: pressure drop limits; Design mode adds tubes or drops passes until the tube-side pressure drop fits, the other modes warn when a limit is exceeded
- [NEW] Bioprocess: pretreatment severity model, Sigma theory for the disc-stack and bowl centrifuge, chromatography chemistry defaults, crystallizer vapour outlet, reduced CRECK pyrolysis kinetics in the CFB pyrolyzer, and target purity, nitrogen removal and Wobbe index in the biogas upgrader
- [NEW] FluentAPI: builders for Adjust, Spec, Information Carrier, Python and MPC controllers, component and solids separators, filter, shortcut column and tank
- [NEW] Classic interface: Orthogonal Layout and Orthogonal Layout (Wrapped Rows) in the flowsheet context menu
- [NEW] API reference website for 87 simulation objects, DWSIM Plus included, each with an example that runs on every build, its output, ports, property IDs, units and calculation modes
- [NEW] Lock Position (object context menu) keeps the selected objects in place, marked with a padlock; Lock Layout on the flowsheet toolbar freezes the whole drawing; both saved with the file, panning and zooming still work
- [NEW] Edit Appearance window in both interfaces: line, fill, text, size, orientation and position settings with explanations, live preview, several objects at once, reset to defaults and one undo step; also for tables, text and rectangles
- [NEW] Cross-platform pipe editor: General, Hydraulic Profile and Thermal Profile tabs with the section grid, fittings, standard sizes, elevation chart and the thermal profile inputs
- [NEW] Cross-platform editors show results as tables of property, value and unit
- [CHG] NRTL, UNIQUAC, UNIFAC, Modified UNIFAC and Sour Water: new packages compute the liquid enthalpy from the experimental liquid heat capacity
- [CHG] Lee-Kesler-Plocker data regression: default bounds 0.5 to 4, so hydrogen and light gas pairs with heavy hydrocarbons can be reached
- [CHG] A temperature and pressure flash whose phases do not add up to the feed raises an error in the stream calculation
- [CHG] PC-SAFT property and flash calculations run 13 to 18 times faster with identical results
- [CHG] Electrolyte brine flashes are faster: the seawater heater case solves in 22 to 29 s (72 to 118 s before)
- [CHG] HCl Pitzer: a dew point at 1 atm takes 0.32 ms (409 ms before) and a vapour fraction specification 0.85 ms (9 ms)
- [CHG] Sour Water: compounds are found by name, in any order and any subset
- [CHG] Pipe Network block: 30 inlets and 30 outlets; files saved with fewer gain the missing ports and keep their connections
- [CHG] Reaktoro Gibbs reactor: new reactors use supcrtbl, and the Reaktoro runtime is updated
- [CHG] Property names: Adjust, Spec, PID and Python controller properties, 36 heat exchanger properties and the energy splitter split ratios show readable names in property lists
- [CHG] Neutralization, precipitation, ion exchange and reverse osmosis: results listed as read-only properties; bed volume, design flow and membrane area follow the unit system
- [CHG] FluentAPI: the list of writable properties follows the active calculation mode, and setting a property applies the calculation mode first
- [CHG] Python scripting inside a pythonnet process reuses the host Python runtime
- [CHG] Classic interface: Sensitivity Analysis, Optimizer, Adjust and Spec mark dynamics-only properties with "(dynamics only)"
- [CHG] Electrolyte NRTL editor (cross-platform) notes the fitted molality range and the magnesium-rich brine limit
- [CHG] Offline help rebuilt from the current User Guide, with the chemical formulas of running text and the broken cross references restored
- [CHG] User Guide refreshed with this release's property package work
- [CHG] Automatic layouts form around locked objects, and Restore Layout leaves them in place
- [FIX] Compound element counts: ion charges, hydrates, double salts and parenthesized groups are read correctly (99 database compounds had wrong counts); counts are recomputed on load and Gibbs reactor element matrices rebuilt
- [FIX] Petroleum characterization: the Riazi C/H ratio uses SG^-6.798, as published
- [FIX] Lee-Kesler-Plocker: hydrogen rows of the interaction table had lost their decimal points and pairs listed in the other order read as zero; hydrogen in n-hexane at 344 K and 3.36 MPa is 0.0253 mole fraction (0.0286 measured, 0.0044 before)
- [FIX] Lee-Kesler-Plocker: pairs missing from the interaction table get an estimate from the critical constants (they took 1, so light gases hardly dissolved in heavy hydrocarbons); average deviation over 180 points 23.8 % (89.5 % before)
- [FIX] Lee-Kesler-Plocker: the classic Windows build carries the corrected interaction table
- [FIX] Lee-Kesler-Plocker parameter editor shows the estimated values and leaves them as they are (it wrote 1 for every pair missing from the table)
- [FIX] Chao-Seader and Grayson-Streed: solubility parameters read in the model's units, so the liquid activity coefficients depart from 1; hydrogen in n-hexane at 344 K and 3.36 MPa is 0.032 mole fraction (0.0286 measured, 0.065 before)
- [FIX] Steam Tables: the single-phase heat capacity asked by CAPE-OPEN hosts and scripts used the pressure in the wrong unit (steam at 150 C and 1 bar returned 4.31 kJ/kg/K), and bubble and dew pressures came back in bar
- [FIX] Peng-Robinson 1978: only valid roots are kept, so dew points of nitrogen with heavy hydrocarbons meet their condition (157.9 C for nitrogen with 2 % n-hexadecane at 1 atm, 158.6 C before)
- [FIX] PRSV2-VL and PRSV2-M: binary pairs are read from either side, with kij and kji swapped, and survive copying, saving and reloading (issue 93)
- [FIX] PRSV2-VL: the roots of the cubic were rounded to whole numbers while being sorted, giving invalid fugacities and repeated saturation retries (issue 93)
- [FIX] PR78 and SRK Advanced: temperature-dependent kij evaluated at the temperature and pressure of each calculation, and the temperature derivatives include dkij/dT
- [FIX] PR78, SRK Advanced, Seawater, PC-SAFT and CAPE-OPEN property packages: calculations running in parallel keep their own conditions
- [FIX] CAPE-OPEN 1.1 property packages: each request is answered at its own temperature, pressure and composition, and the stream is left as it was
- [FIX] PC-SAFT: the association volume and energy of each compound are saved with the flowsheet and shown in both editors
- [FIX] PC-SAFT: complete association term for two or more associating compounds, only donor and acceptor sites pair up, the density takes the stable root, a single associating compound no longer crashes, and the water-alcohol parameters are refitted
- [FIX] Nested Loops flashes with a compound at zero fraction and a vanishing vapour pressure (glucose, maltose) converge and match the list without it (a Raoult compressor failed at 15 bar); also Nested Loops v2 and the stability check
- [FIX] Temperature and pressure flashes with a nearly non-volatile compound, such as an ionic liquid, reach equilibrium (11 failures in a test grid, 530 before)
- [FIX] Single-compound enthalpy and entropy flashes find a pure liquid far below its boiling point (a pure ionic liquid stream ran away to 765 C)
- [FIX] Glycol package: the water-glycol NRTL parameters were applied swapped; MEG, DEG and TEG parameters regressed to NIST ThermoML data (99 wt% TEG boils at 207.6 C at 1 atm)
- [FIX] Glycol package: new packages take the liquid density from the compound data (MEG at 25 C 1110 kg/m3, 1108 measured, 1057 before)
- [FIX] ThermoPack finds its Python package in the property package folder or in extenders/ThermoPack of the classic installation
- [FIX] Compound editor and polymer characterization tools: a new polymer molecular weight scales the heat capacity, so the heat capacity per kg stays the same (PEG set to 10000 g/mol reached 10.5 kJ/kg/K)
- [FIX] Electrolyte brines above 15 mol/kg: all the salt fed is accounted for as ions or solids (a seawater heater kept 7 % of it) and the heater energy balance closes
- [FIX] Near-dry electrolyte brines boil at their own concentration (seawater heater at 2500 kW: 391.2 K, 381.1 K before)
- [FIX] Magnesium-rich brines keep concentrating past a water activity of 0.747, and the vapour fraction flash is monotonic
- [FIX] Electrolyte solver: every converged result is consistent with the composition it returns; one that cannot be made consistent is reported as not converged
- [FIX] Electrolyte NRTL and Extended UNIQUAC: the flash fugacity coefficients use the electrolyte parameters of the speciation, on the molality scale for dissolved species
- [FIX] Electrolyte NRTL: long-range term of the water activity corrected; NaCl, NaOH, HCl, Na2SO4, CaCl2 and MgCl2 parameters refitted to standard data
- [FIX] Electrolyte NRTL with several salts: Chen and Evans mixing rule with the parameters of each salt and the NaCl-CaCl2, NaCl-Na2SO4 and NaCl-MgCl2 pairs fitted to Harvie-Moller-Weare
- [FIX] Electrolyte packages: a stream without water flashes as vapour, and permanent gases follow Henry's law (nitrogen dissolved at about 90 times its real solubility)
- [FIX] Electrolyte liquid density: molecular solutes add their liquid volume and 54 ions carry literature volumes (50 % methanol was 1995 kg/m3, now 884)
- [FIX] Electrolyte flashes above the dew point return vapour plus solid salt, matching the enthalpy and entropy flashes, and the entropy flash converges
- [FIX] Solid salts take their enthalpy and entropy from their heat capacity on the dissolved-ion reference
- [FIX] Feeds that are not electroneutral: the hydroxide ion that closes the charge balance takes its water from the liquid, and a warning gives the charge excess
- [FIX] Electrolyte custom parameters and model constants are saved with the flowsheet
- [FIX] HCl Pitzer: Henry constant of HCl from NBS 1982, so HCl reaches the vapour and the acid has its azeotrope (18.9 wt% and 107.75 C at 1 atm, 20.22 wt% and 108.58 C measured)
- [FIX] HCl Pitzer: liquid density within 0.06 % of Perry from 1 to 30 wt% (6 mol/kg at 25 C was 1066 kg/m3 against 1088)
- [FIX] HCl Pitzer: the heat of solution follows NBS (dissolved HCl carried -9.22 kJ/mol at every molality); an adiabatic mixer of HCl gas and water to 3 mol/kg reaches 79.1 C (30.9 C before)
- [FIX] HCl Pitzer: the package has its own vapour-liquid flash with a real two-phase region; the dew point lies above the bubble point and 40 to 90 wt% acid flashes converge
- [FIX] HCl Pitzer: absorber and heater energy balances close, and the heater temperature rises smoothly with the duty (26.7 wt% acid stayed at 99.98 C for any duty)
- [FIX] Sour Water: bubble and dew points of stripper feeds (bubble temperature at 1 atm 72.2 C, -113 C before)
- [FIX] Sour Water: equilibrium constants from NBS 1982 and Goldberg 2002 (wrong dissociation enthalpy signs, NH3 constant 17 times too steep); K-values agree with Electrolyte NRTL and Extended UNIQUAC
- [FIX] Sour Water: new packages take the liquid density from experimental data (water at 25 C 996.4 kg/m3, 1006.5 before)
- [FIX] Electrolyte NRTL and Extended UNIQUAC: viscosity and thermal conductivity start from the water value with ion corrections (1 mol/kg NaCl had a viscosity below pure water)
- [FIX] Electrolyte freezing point: the depression has the right sign (1 mol/kg NaCl froze at +3.66 C, now -3.48 C), and the osmotic coefficient comes from the water fugacity
- [FIX] Hydronium counts as the hydrogen ion for the pH (reported 0.0) and in the Extended UNIQUAC speciation
- [FIX] Extended UNIQUAC above 7.5 mol/kg: activity coefficients and water activity follow the concentration (KOH solutions boiled at 111.5 C at any concentration beyond 7.7 mol/kg)
- [FIX] Electrolyte packages: dissolved gases taken by Henry's law report an activity coefficient of 1
- [FIX] Electrolyte phase diagram tool: NaCl mean activity coefficient at 25 C and 6 mol/kg is 0.954 (0.784 before, 0.986 Robinson and Stokes)
- [FIX] Separator with overridden temperature or pressure writes the heat it needs to its energy stream (it stayed empty)
- [FIX] Pipe: the Fixed Delta-P fitting applies its pressure drop in any unit system (it was converted twice), and the PVC with glass fibre material of the classic editor uses the PVC values
- [FIX] Pump in Power and Energy Stream modes: the whole shaft power goes into the outlet enthalpy
- [FIX] Orifice plate: beta follows the orifice and pipe diameters
- [FIX] Information Carrier copies its value, and the solver iterates Energy Recycle loops to convergence
- [FIX] Full solves run each Spec and Information Carrier at the moment its own calculation mode says
- [FIX] Hydroelectric turbine: power from the head with standard gravity (it came from the water enthalpy)
- [FIX] PEM fuel cell: cathode pressure from the cathode inlet, inerts kept, and no Python required
- [FIX] Water electrolyzer waste heat leaves out the vaporization of the water leaving with the hydrogen; wind turbine converts user weather inputs to SI
- [FIX] Filter in Simulation mode inverts the design equation with the right sign
- [FIX] CAPE-OPEN unit operations: outlet enthalpy, energy ports and array parameters
- [FIX] A saved energy link to a switched-off energy connector is left unconnected with a warning, and the rest of the flowsheet loads
- [FIX] Saved files store numbers exactly, whatever the regional number format
- [FIX] Energy streams attach to the energy connector of bioprocess and Plus unit operations that take their duty there (bioreactor, anaerobic digester)
- [FIX] Flowsheet unit operation: the flow written to a child inlet becomes the specification of that stream
- [FIX] Dynamic compressor uses the polytropic efficiency on the polytropic path; a single-outlet splitter honours mole and volume flow specs; Ambient UA Product of heaters, coolers and tanks in W/K; heat exchanger, filter and pipe property values read right
- [FIX] Absorption and Distillation Columns: top and bottom pressures set by Sensitivity Analysis, Adjust or scripts move the whole pressure profile
- [FIX] Absorption Column: writing a stage efficiency no longer changes the number of stages
- [FIX] Shortcut column report shows the reboiler pressure and labels V as vapour
- [FIX] Absorption Column: a new column starts on Burningham-Otto (Sum Rates), and the cross-platform editor shows the solver that runs (issue 94)
- [FIX] CSTR: catalytic extents scale with the catalyst amount, the reaction heat sums all reactions, and vapour-only feeds react
- [FIX] PFR: extents and rates in mol/s, and the reaction heat scaled by the base compound coefficient
- [FIX] Polymerization reactor: the number-average molecular weight came out twice the expected value
- [FIX] Polymerization reactor: the polymer heat capacity per kg stays at the database value whatever the Mn, also for polymer cuts (polystyrene reached 6.41 kJ/kg/K)
- [FIX] Polymerization reactor: the polymer formed carries the reacted monomer and the consumed initiator, feed polymer keeps its mass, and the product monomer matches the reported conversion
- [FIX] Polymer cuts and copolymers get their own identification number
- [FIX] Tutorial 16 sample: the feed is 1 kg/s of monomer solution without polymer, as the tutorial describes
- [FIX] PID controller integrates over its own calculation interval
- [FIX] PID controller: derivative on the process variable has the right sign, a zero gain gives a finite output, and the feedforward acts on the deviation of the disturbance from its first reading
- [FIX] MPC controller: variables and step-response models are saved with the flowsheet
- [FIX] Claus, alkylation, FCC, hydrocracker, coker, reformer, isomerization, reverse osmosis and neutralization duties reported in kW (they were W); coker, reformer and isomerization heater duty from the energy balance
- [FIX] Copper bed mercury adsorber: bed capacity in kg (it was 1000 times too small)
- [FIX] Ion exchange: cation and anion resins exchange their own ions, selectivities match by formula, and magnesium counts in the hardness
- [FIX] Neutralization reactor: H3O+ or H+ reacts with OH-, with the heat of neutralization from the formation enthalpies
- [FIX] Fired heater closes its energy balance, with the flue gas enthalpy from 25 C and the air and fuel sensible heat counted
- [FIX] Zeolite adsorber loads its preset without the editor, and pressure swing desorbs at the adsorption temperature
- [FIX] Ten Plus unit operations, the electrolyte units and the vapour compression chiller keep their data through save, load and copy
- [FIX] Blender: RON, MON, RVP, olefins and aromatics listed as ordinary stream properties
- [FIX] Falling film evaporator step pressure in vapour fraction mode, precipitation sludge temperature, air cooler tube roughness unit, and Thermo Property Editor binary parameters reaching the cubic packages
- [FIX] Energy splitter: flow specifications follow the heat flow unit
- [FIX] Bioprocess outlets holding a single compound keep their temperature
- [FIX] Anaerobic digester biogas: dry mole fractions applied to the dry flow, and the normal volume counts the headspace pressure
- [FIX] Bioreactor in Continuous mode solves the steady-state CSTR and reports washout
- [FIX] Pretreatment acetic acid comes from the acetyl groups; the CFB pyrolyzer closes its mass balance and takes its duty from the riser energy balance
- [FIX] Bioreactor and anaerobic digester write the heat removed to the energy stream, as a cooler does
- [FIX] Chromatography editor shows the recovery the calculation uses and its source; a chemistry change replaces the old defaults; warning when the breakthrough curve uses a nominal feed concentration
- [FIX] FluentAPI: each compound gets its own identifier (pseudocomponents shared one identifier and one set of cached properties)
- [FIX] FluentAPI: compound flows set by mass and by moles on the same stream are both kept
- [FIX] Aqueous Electrolytes (Reaktoro) package available in scripts and in the cross-platform interface
- [FIX] Scripts: positive displacement pump properties are stored, the pump builder keeps the pump's mode, energy outlets connect to the unit's port, and each builder sets the inputs its unit reads
- [FIX] AI assistant in the cross-platform interface reaches the open flowsheet (two libraries it needs were missing from the installation)
- [FIX] Classic interface: a read-only property can be the Spec source
- [FIX] Classic interface: copying some unit operations failed
- [FIX] Classic interface: corrupted characters in labels and reports of bioprocess units, the pump, the vessel and the rigorous column
- [FIX] Cross-platform property pickers of logical blocks, controllers and indicators refill safely and show the property names
- [FIX] Linux: opening the assistant froze the cross-platform interface on systems without WebKitGTK 4.0; web panels open in the system browser when the embedded view cannot load (issue 92)
- [FIX] FluentAPI examples (bioprocess train, anaerobic digester, electrolyte reverse osmosis, PEM fuel cell, recycle loop) run as printed
- [FIX] Pervaporation sample solves on current SciPy versions
- [FIX] A line color chosen for an object was replaced by the calculation status color unless Override Colors was also set

Version 10.2.10

- [NEW] Pipe Network: flare and relief networks. Relief device (conventional, balanced-bellows and pilot valves, rupture disk) with the API 520 backpressure check, orifice sizing and rated capacity; knockout drum with the API 521 settling check; seal drum; flare tip with sonic cap, exit Mach, radiation at a target, required stack height and noise; compressible-gas flow model for the headers with the acceleration term, Mach number and choking; relief scenarios run in batch with the governing scenario per device and per pipe; API 521 relief loads computed from the flowsheet (fire, blocked outlet, valve fail-open, loss of cooling, abnormal heat input, thermal expansion, tube rupture, composites); design tool that sizes the headers through the ASME B36.10 nominal sizes; flare stack sizing (tip diameter, stack height, radial radiation, surface temperature, exposure time and noise profiles, riser gas profile) and knockout drum sizing (vertical and horizontal trial table) tools; flare network report; dialogs in the flowsheet units with formatted reports; checked against the API RP 520 / 521 worked examples; two samples; Fluent API and property access
- [NEW] Operator Training Simulator extender in the cross-platform interface (Operator Training menu on Windows, Linux and macOS, Patreon level 3), with the same instructor station, operator panel, operator screens, alarms, interlocks, scenarios and OPC UA server as the Classic one
- [NEW] Techno-Economic Analysis: the case (setup, cost percentages, economic parameters and the edits on the equipment, material and utility maps) is saved with the flowsheet and restored, with the analysis run again, when the tool is opened; the automation API reads the same stored edits
- [NEW] Embedded charts on the flowsheet for more unit operations: a chart object bound to the object offers the curves of the bioreactor, the anaerobic digester (ADM1 trajectory), the CFB pyrolysis reactor (riser profiles), the chromatography column (breakthrough, load), the crossflow ultrafiltration (flux, VCF, concentrations), the heat exchanger (T-Q), the pump, compressor and expander (curves and maps of every speed with the operating point), the pipe network (profile of every solved pipe), the polymerization reactor (molecular weight distribution), the copper bed and zeolite adsorbers (breakthrough curve, PSA cycle pressure), the PEM fuel cells (output curves against the current), the ion exchange column (effluent against bed volumes, by sweeping the model) and the water electrolyzer (efficiency and hydrogen production against the cell voltage)
- [NEW] Refining Blender: octane (linear, Ethyl RT-70 or user coefficients) and RVP (linear or Chevron index) blending on a volume or mass basis, with the blended RON, MON, AKI, sensitivity and RVP on the outlet; Average pressure mode mass-weighted; settings saved with the flowsheet
- [NEW] Petroleum C7+ characterization: the defined composition of the fluid (inerts and light hydrocarbons, in mole, mass or liquid volume per cent) is typed beside the plus fraction; the pseudocomponents are scaled to what it leaves them and the real compounds go into the stream
- [NEW] Petroleum assay: light ends (methane through the pentanes, with their fractions and basis) carried by the assay and by the characterization tool of both interfaces, each picked from the compound database; the pseudocomponents are scaled to their share and the cuts start above them when the curve covers the whole crude
- [NEW] Pump: positive displacement calculation mode (displacement, volumetric efficiency, relief setting, in both pump editors; the flow set by the speed, the pressure by the line; at steady state the outlet carries the feed flow); in dynamics the delivered flow follows the drive speed; dosing example in the case library
- [NEW] Pump: performance curve sets measured at several speeds (variable-frequency drives), blended between measured speeds and scaled by the affinity laws outside them; saved with the simulation and carried by the JSON import and export
- [CHG] Compressor in dynamic mode is a pressure-flow element by default, as the pump is; the casing capacity comes back with Integrate Casing Holdup; Rated Speed declared on the compressor
- [CHG] Heater and cooler in dynamic mode: the efficiency scales the duty that reaches the fluid, as it does at steady state (nothing changes at the default 100 %)
- [CHG] Tutorial Fluent API example scripts run under pythonnet as published (bootstrap, Q.* quantities, Plus tools from DWSIM_PATRON_KEY), and the pages that quote them were resynced
- [CHG] Flowsheet Check: PUMP_VAPOR_INLET (a pump fed with no liquid stops; a partly vapour feed is a warning) and PROPERTY_PACKAGE_CHANGED (results computed with a property package that was since replaced)
- [CHG] Pipe Network: hovering a node of the diagram opens its floating panel with pressure, temperature, flows, balance residuals and the errors of the node and of the pipes attached to it; the nodal solvers now write flow and temperature into every node
- [CHG] Distillation column: feed connected by stage name ("Stage10") from scripts and the Fluent API, readable names for the specification and efficiency properties, Naphtali-Sandholm spelling (old files open with the same solver)
- [CHG] Equilibrium and Gibbs reactors: the outlet temperature typed in the adiabatic mode is the starting estimate of the next solve (the box is no longer disabled)
- [CHG] Fluent API: Plus unit operations are created and solved without a key, as in the application; saving still needs the subscription level (the property editor and the restriction orifice keep the key check)
- [CHG] Dynamics: real-time runs restore the schedule's initial state and apply its events and cause-and-effect matrix; controllers use the real-time step
- [CHG] PID controller: offset, span and manual output can be set by events, ramps and cause-and-effect items
- [CHG] PID controller: Manipulated Variable Span field on the Advanced tab of the editor in both interfaces
- [CHG] Dynamics Wizard: the proposed level controller is tuned from the vessel and the valve (lambda tuning), so it no longer cycles on small vessels
- [CHG] Distillation columns with activity-coefficient models (NRTL, UNIQUAC, UNIFAC, Wilson) solve much faster with the Wang-Henke solvers (pressure-swing tutorial acetone column 48 s to 0.5 s, same results)
- [CHG] PID tuning tool (Classic): the unused Solver box was removed and the settings laid out so the controller list no longer covers Max Iterations
- [CHG] Distillation column: when the Wang-Henke solver fails from the given and the automatic estimates, the column is solved with Naphtali-Sandholm from a volatility split of the feed
- [CHG] Pipe Network: field production report and pipe scaling/corrosion results shown as formatted reports; the field report copies as CSV or Markdown
- [CHG] The Inspector starts disabled in every session, in both interfaces
- [FIX] Gibbs reactor in adiabatic mode: the phase split inside the Gibbs minimization was computed at the starting temperature and never refreshed, so a reactor solved for the first time settled on a composition that is not an equilibrium (water-gas shift at 600 K and 10 atm: 910 K and 79 % CO conversion against 827 K and 56 % from the equilibrium reactor); the loop now follows the trial temperature, starts from the inlet temperature and stops with a message after 100 passes
- [FIX] Gibbs reactor: the first solve of a new reactor stopped on "invalid initial estimates" and only the second attempt ran; the feed is the starting point when there is no stored solution
- [FIX] Equilibrium reactor in adiabatic mode: a fresh reactor with no outlet temperature estimate evaluated the equilibrium constant at 0 K and stopped on "evaluated to infinity"; the inlet temperature is the starting point
- [FIX] Recycle block: in the default (non-legacy) mode a tear stream of a single compound never converged (the outlet was flashed at pressure and the enthalpy it happened to carry, so it never met the inlet), and the Wegstein and dominant eigenvalue accelerations chosen in the block were ignored; enthalpy and entropy now travel with the temperature, Wegstein acts on every tear variable within Qmin/Qmax on the block's schedule, the dominant eigenvalue is estimated from two consecutive plain passes, and the first pass of a solve is plain substitution
- [FIX] Relief valve in dynamic mode: the opening reached the Kv curves as a fraction where they expect a percentage, so a fully open valve passed about 1 % of its orifice capacity; the choked-flow test was inverted and the choked formula carried the API 520 exponent upside down; a fully open valve now passes the API 520 critical flow and the vessel it protects stays inside the lift band
- [FIX] Techno-Economic Analysis: typed prices, chosen materials and utilities, correction factors and comments were lost on Update All, and a typed price still received the cost-index correction; edits now survive, a typed price counts as current money, every price edit re-runs the costs, cash flow and report, and Reset Defaults rebuilds from the databases
- [FIX] Compressor surge alarm compared the inlet flow against a design flow the steady state never recorded; the design inlet volumetric flow is now recorded (read-only dynamic property) and the alarm fires below the surge flow fraction of it
- [FIX] Cooler in dynamic mode: the heat removed was applied to the cooler contents as heat added, so a cooler with a positive duty warmed its outlet and a temperature controller on it ran away; the duty now leaves the contents and the outlet settles at the steady-state temperature
- [FIX] Heater in dynamic mode: the Heat Added/Removed calculation mode ran with no duty at all, and Energy Stream mode with no energy stream connected crashed instead of reporting the missing stream
- [FIX] Custom Mixer sample: in Inlet Average mode the script divided the sum of the inlet pressures by the number of inlets minus one (three inlets at 1.01, 10.13 and 7.5 bar gave 9.32 bar for an average of 6.21 bar); the outlet now leaves at 6.21 bar and 269.5 K
- [FIX] CSTR in dynamic mode: a reactor stable at steady state ignited when the run started, at a time that depended on the integration step; inventory and extent in one basis, reaction heat over the step, empty holdup handled, conversions between 0 and 100 %
- [FIX] Compressor, pump and expander in dynamic mode: the outlet is specified by pressure and enthalpy, so the compression enthalpy is no longer discarded by the outlet flash
- [FIX] Corrosion and Scaling Monitor: CO2 corrosion rate about a thousand times too low (mass-transfer resistances in series), remaining life capped at 100 years instead of overflowing, remaining life and inhibitor dosing written by the pipe and exchanger runs, SSC Region 2/3 boundary per ISO 15156-2
- [FIX] Shortcut refining units: TEA and LCA recognise every unit (matched by class), the TEA sizes each in the units of its correlation, surrogate compound names match regardless of case, and the unit settings are saved with the flowsheet
- [FIX] PSV Sizing tool: the relieving pressure was formed as absolute and then treated as gauge, adding one atmosphere twice; explicit Relieving Pressure field and absolute or gauge labels
- [FIX] TEA and LCA defaults: water streams no longer priced as product, reboiler duties as steam and condenser duties as cooling water, exchangers without a computed area flagged, compressor correlation kept in range; LCA emissions only on outlets leaving the flowsheet and a product stream as the functional unit
- [FIX] Dynamic column: a valve on a drained reflux drum or sump passes nothing
- [FIX] Dynamic properties set from a script survive a stored flowsheet state
- [FIX] FluentAPI: the stream builder zeroes every compound a feed never names; the ammonia, ethanol and methanol tutorial samples regenerated with the tutorial feed
- [FIX] Files saved from the API carried no build version, so the loader switched off the skip-equilibrium option and re-flashed every unit-operation product with a trace of the other phase
- [FIX] Pump: a feed with no liquid stops with an error instead of solving with zero power
- [FIX] NRTL, UNIQUAC and Wilson: a failed estimation of missing interaction parameters is reported as a warning instead of running the pair as ideal in silence
- [FIX] Separator: an outlet with no flow takes the vessel state and the feed composition instead of stale phase data
- [FIX] A stream that carries flow with an empty or undefined composition fails with a message (streams with no flow and dynamic runs are exempt); the fraction setters no longer divide by a zero sum
- [FIX] Petroleum assays are written and read by the file format whichever interface saved the simulation; the distillation curve tool of the cross-platform interface keeps the assay it builds
- [FIX] Cross-platform C7+ and distillation curve windows scroll past their last row
- [FIX] Pipe network: a boundary held shut by a check valve no longer refuses the solve; the reversal guard measures the flow against the size of the network
- [FIX] Dynamic events, cause-and-effect effects and ramps on a diameter or a wall thickness applied a thousandth of the value (double unit conversion)
- [FIX] Pipe network: a valve inside the network is solved on its effective Kv (opening relationship, actuator, Cv basis); a zero coefficient is a shut branch
- [FIX] Expander in Performance Curves mode generated no power
- [FIX] Compressor and expander performance curves: power and efficiency interpolated between speed sets; a machine with no curve enabled says so
- [FIX] Python scripts importing site failed on Linux and macOS (sys.executable unset); the shipped standard library on the path of every hosted engine (issue 85)
- [FIX] Recycle on Global Convergence (Broyden) stopped the substitution recycles beside it from converging; NaN in the Broyden update when the variables stop moving (issue 83)
- [FIX] Cross-platform editors: the Browse buttons of the sub-flowsheet and of the Reaktoro external database open the file dialog (issue 81)
- [FIX] Conversion, equilibrium and Gibbs reactors: an outlet with no phase to carry leaves with zero flow and the product composition instead of stopping the solve
- [FIX] Reactors switched to adiabatic after an isothermal solve stayed at the inlet temperature (the duty they had written was read back as heat added)
- [FIX] Reactors: setting "Calculation Mode" through the property interface crashed; the mode is taken by name or number
- [FIX] Distillation column: a component fraction specification with no unit is a mole fraction (it was solved as a mass fraction)
- [FIX] Heat exchanger: co-current flow failed on the first solve; the temperature-heat profile of the UA and efficiency modes was drawn as co-current; the area mode returned a negative area for an outlet that reverses the heat flow
- [FIX] Simultaneous adjust solver reports when it stops without meeting its targets
- [FIX] Flowsheet Check: ENERGY_STREAM_HALF_CONNECTED removed (every duty or power stream is attached at one end)
- [FIX] Distillation column: the calculated value of a heat duty specification is reported with the sign it was given (a 6,000 kW reboiler duty read -6,000)
- [FIX] Classic interface: menu item and window title "Sensitivity Analysis" (read "Sensitivity Study")
- [FIX] Liquid Phase Viscosity Override Script sample: 1.5 in pipe, so the case solves instead of stopping on a negative pressure
- [FIX] Distillation column: purity specifications on both products converge from the initial estimate (lever rule for the product split, end compositions at the specified fractions); Naphtali-Sandholm ran without end with the feed on some stages
- [FIX] Distillation column: the Internal 3 (Robust) initial estimates provider no longer stops on a late-bound Select
- [FIX] Dynamics: cause-and-effect matrices are saved with the flowsheet (they were lost on save)
- [FIX] Dynamics: a run from a stored state starts each PID from the valve opening the state carries (the loops jumped back to their offset)
- [FIX] Dynamics Wizard: the proposed level controller moves its valve (reverse acting, span around the current opening)
- [FIX] Dynamics: a cause-and-effect matrix fires in headless runs and with its gauge off screen (gauges updated their alarms only when drawn)
- [FIX] PFR dynamics: the outlet lags the inlet by the residence time and matches the steady state at rest (it answered in half the time with the wrong heat); runs from a state stored after a PFR run no longer stop at the first step
- [FIX] Dynamics: a stored state taken with an empty unit empties it on restore
- [FIX] Dynamics: a valve closed against a flow-specified feed stops the run with a clear message (was a flash error)
- [FIX] Tank: warning when the level passes the tank height
- [FIX] Pipe Network: subscription messages name level 3, the current level and the blocks that need it
- [FIX] Dynamics: Reset Contents is described as rebuilding the holdup (it said empties)
- [FIX] Dynamics: events stamped at the start of a run act before the first controller step (a span or setpoint set at 00:00:00 missed the first calculation)
- [FIX] Relief valve: the back-pressure coefficient also applies to non-choked vapour flow (the flow jumped at the critical ratio with Kb below one)
- [FIX] Methane steam reforming sample: catalyst particle diameter 2 mm (it was stored as 2 m, so the reactor had almost no pressure drop)
- [FIX] PID tuning: the window and the automation tuner (Fluent API, MCP, assistant) return the same gains; trials start from the initial state of the schedule, stay inside the gain bounds, and a cancelled trial never wins
- [FIX] Phase envelope: bubble and dew lines traced into the critical point along the saturation equations (a lean gas dew line reaches its real cricondenbar above the critical pressure); critical point corrected by up to 0.3 K
- [FIX] Phase envelope: a lean gas with SRK, mixtures with a compound at zero fraction and a pure compound among several failed; some PR78 methane/ethane envelopes took 30 s
- [FIX] Peng-Robinson and SRK: liquid compressibility factor imprecise under deep vacuum and when two roots of the cubic lie close together, as near the triple point (wrong bubble points below about 1 kPa, failed flashes)
- [FIX] Flashes with a compound at zero fraction: the absent compound took part in the starting estimates and convergence tests of every flash algorithm (Boston-Britt and Simple LLE bubble and dew points failed)
- [FIX] Compound property editor opened as modified (Avalonia) or marked a compound modified on an unchanged cell (Classic)
- [FIX] Nested Loops bubble and dew points: a calculation that stalled near the critical point or next to the trivial solution was returned as converged; it is now refined or reported as an error
- [FIX] Nested Loops with activity-coefficient models: two-phase feeds reported as all liquid (water/1-butanol at 1 atm between 367 and 372 K)
- [FIX] Activity-coefficient models at an azeotrope: K values replaced by the ideal ones, binary azeotrope bubble and dew points failed, Naphtali-Sandholm lost the azeotropic stage
- [FIX] Three-phase flash: water/hydrocarbon/gas mixtures returned as vapour only or without the second liquid, the vapour taken as a second liquid, results that depended on the compound order (Nested Loops 3P, Boston-Fournier); Nested Loops 3P entropy flash failed near its bubble and dew points; its three-phase vapour fraction routines treated the vapour as an ideal gas with equations of state
- [FIX] Gibbs Minimization three-phase flash stopped short of equilibrium, failed on about a third of the cases tested and changed its answer with tiny temperature changes; it could also merge the vapour and the first liquid and miss the hydrocarbon liquid
- [FIX] Simple LLE bubble and dew points returned the trivial solution or an unconverged estimate
- [FIX] Boston-Britt Inside-Out: two-phase feeds near an azeotrope reported as single phase; vapour fraction flashes near the critical point converged next to the trivial solution; bubble and dew points of light gases never confirmed (natural gas bubble point 242 K for 206 K)
- [FIX] Nested Loops and Nested Loops v2 dew points on the wrong liquid branch for mixtures that form two liquids (water/n-hexane/methane between 5 and 50 bar)
- [FIX] Bubble and dew points of similar heavy compounds above their critical region (n-decane/n-dodecane at 40 bar gave 695 and 703 K); now rejected by a stability test, also for saturation pressures
- [FIX] Volume flashes of vessels, depressurization and dynamics: a near-critical dense fluid took a different volume when labelled liquid or vapour, and a false bubble pressure; pure CO2 jumped in density at its critical temperature; a liquid-full CO2 blowdown now stays liquid-full for about 3 s as measured
- [FIX] Vessels: a nearly pure boiling content (CO2 with 0.1 % N2) cooled too much or jumped in temperature when its re-flash missed the enthalpy
- [FIX] Nested Loops and Nested Loops v2: false two-phase splits where the feed is stable, and near-critical phase labels that changed with pressure
- [FIX] Nested Loops vapour fraction flashes: unchecked ideal-solution answers (n-decane/n-dodecane bubble point 786.7 K at 40 bar) and unconverged split results; they now report an error
- [FIX] Nested Loops and Nested Loops v2 enthalpy and entropy flashes in normal mode returned the dew temperature for wide-boiling feeds
- [FIX] Phase envelope: the CO2/N2 bubble line stopped at 87 K; it now runs from the lowest stable liquid to the critical point
- [FIX] Inspector: unchecking it while a calculation was running could turn it back on and keep it on in later sessions
- [FIX] Classic interface: closing the spreadsheet, settings, optimizer, chart, log or attached utility tab returns to the previously active document
- [FIX] Distillation column (Wang-Henke): a top stage without liquid or a failed stage bubble point stopped the column; extractor and Internal 3 estimates used compounds absent from the feeds

Version 10.2.9

- [NEW] Column Internals tool on the Utilities menu of both interfaces, also as a utility attached to a column: rates sieve, valve (Klein or the Glitsch Bulletin 4900 procedure) and bubble-cap (Bolles or modified Dauphine, rectangular or trapezoidal slots) trays (flooding, pressure drop, weeping, entrainment, downcomer backup, O'Connell efficiency) and random and structured packings (pressure drop, holdup, HETP, bed height; Rocha, Bravo and Fair for structured packings) of a solved rigorous column stage by stage, sizes each section for a target fraction of flood, writes the pressure profile, the efficiencies, the number of stages of a packed bed (bed height / HETP), the diameter and the heights into the column, keeps the case in the column, iterates with the solver, and marks the packed stages so the dynamic column runs them on the bed pressure drop and holdup correlations, with a packing catalogue and case files; checked against the worked examples of Towler and Sinnott, Seader and Henley and Ludwig
- [NEW] Rate-based mode of the rigorous column: the Murphree efficiency of every component on every stage from mass transfer (AIChE or Chan-Fair transfer units and the Gerster mixing relation on trays, the HETP of each component on packed stages, Fuller and Wilke-Chang diffusivities), settled by solve-rate-solve passes on the Wang-Henke and Naphtali-Sandholm solvers, applied as computed when above 1, with stripped trace components kept positive, reported in the properties profile with the transfer units and Peclet number of every tray
- [NEW] Colour streams by property (View menu of both interfaces): every solved material stream and the lines attached to it take a colour from the value of its temperature, pressure, vapour fraction, phase (liquid, vapour, two-phase, solid) or mass flow, with a scale in the corner of the flowsheet; the choice is saved with the simulation, and Solver Status brings the usual colours back
- [NEW] The finished flowsheet of every tutorial of the tutorials site (16 files, Mixer Basics to Polymerization Reactor) ships in the Samples list of the welcome screen, named Tutorial 01 to Tutorial 16, each with a title, a note on what the process does and what to try, a table of every stream (state, flows, composition), the results of the units that matter and the temperature and flow profiles of the columns
- [NEW] Explain Result tool (Flowsheet Analysis menu and the object's context menu in both interfaces, dwsim_explain_result on the MCP server): for a solved stream, separator, heater, cooler, heat exchanger, pump, compressor, expander, valve, mixer, splitter, reactor, shortcut column or rigorous column (distillation and absorbers), writes the balances and equilibrium relations it satisfied with the flowsheet's numbers substituted in, the reasoning a textbook would give (why the stream is all liquid, why the mixer outlet is not the average temperature, why the CSTR needs more volume than a PFR) and the diagram of the case: the Rachford-Rice function and the K values of a flash, the heating curve of a heater, the T-Q diagram with the pinch and the LMTD of an exchanger, the isenthalpic path of a valve, the isentropic reference of a compressor, the Levenspiel plot of a kinetic reactor, the Fenske, Underwood and Gilliland steps of a shortcut column, the balances, reflux, key pair with Fenske and Underwood and the temperature, flow and composition profiles of a rigorous column; the report can be copied as text
- [NEW] Site settings file for classrooms and companies: a dwsim.site.ini with the sections and keys of dwsim.ini (next to the application, at %ProgramData%\DWSIM or /etc/dwsim, or named by the DWSIM_SITE_INI environment variable) is laid over every user's settings on start, so the language, the solver mode, the inspector and the update check stay pinned; the Windows installers take /SITEINI="path" to install it, and the tutorials site documents the silent install and the offline documentation
- [NEW] Contextual help: F1 (Help menu, Help for the Selection) opens the tutorials page that explains the selected object, or the open teaching tool, or the Fundamentals track when nothing is selected, in the language of the interface; the tutorials site gained a Fundamentals track (streams and balances, degrees of freedom, recycles and convergence, choosing a thermodynamic model, units and numbers, common mistakes, the learning tools) in English and Portuguese
- [NEW] Live Sliders tool (Flowsheet Analysis menu of both interfaces): bind a specification of any object (only the ones its calculation mode reads are offered) to a slider, watch a few results while it moves, every position solved as it comes, the first watched result traced against the first slider so the response curve appears as you drag (a jump is a phase change, a flat stretch a saturated specification), with case files (.dwsld)
- [NEW] Scenario Comparison tool (Flowsheet Analysis menu of both interfaces; dwsim_scenario_snapshot and dwsim_scenario_compare on the MCP server): capture every property of every object after a solve, change a specification, solve and capture again, and read the two side by side: the specifications that changed come first (told apart from results by the degrees-of-freedom analysis of each object's calculation mode), then every result ordered by how much it moved, with the objects the change did not reach, a written summary and the report as text; snapshots are saved as .dwsnap files and can be compared with a later session
- [NEW] Property Package Comparison tool (Utilities menu of both interfaces): the T-x-y or P-x-y diagram of a binary drawn with every property package of the simulation (or the chosen ones), measured points laid over the curves (a dataset picked from the local phase-equilibrium database, or points typed in), each package scored by its mean and largest deviation on the bubble temperature or pressure and on the vapour composition, a ranking, the azeotropes each model sees or misses, and a written verdict on what the numbers mean (which packages sit within the data, why an equation of state without fitted interaction parameters misses a polar pair, what carrying the error into the flowsheet costs), with a deviation chart and case files (.dwppc)
- [NEW] McCabe-Thiele Diagram tool (Utilities menu of both interfaces): the equilibrium curve of a binary pair from the flowsheet's property package (bubble-point flashes, so the diagram reflects the thermodynamic model in use), the q-line, the operating lines, the pinch and the minimum reflux, the stages stepped off at the chosen reflux (as a value or as a multiple of the minimum) with a Murphree efficiency, the feed stage, the minimum number of stages at total reflux, azeotrope detection, the T-x-y diagram beside it, the inputs read off a selected shortcut column, a stage table, a text report and case files (.dwmct)
- [NEW] Equation of State Explorer tool (Utilities menu of both interfaces): the P-V isotherms of van der Waals, Redlich-Kwong, Soave-Redlich-Kwong or Peng-Robinson for one compound of the flowsheet, the three-root loop below the critical temperature with the Maxwell tie line at the saturation pressure the equation predicts, the compressibility factor against pressure, the saturation pressure of the equation beside the compound's vapour pressure correlation, the critical compressibility factor and volume of the equation beside the database values, a text report and case files (.dweos)
- [NEW] Flowsheet Check tool (Flowsheet Analysis menu of both interfaces, F8): lists what is wrong with the flowsheet before solving and what a real process could not have produced after solving (a heater that cooled its stream, a pump that lowered the pressure, a temperature cross in an exchanger, a shortcut column below its minimum reflux, a liquid below its freezing point, efficiencies typed as fractions, split ratios that do not sum to 1, a reactor with no reactions), with a written explanation of every code (what it means, why it happens, how to fix it) and a link to the tutorials; a Degrees of Freedom tab lists, per object, the specifications its calculation mode reads and which are missing; the same checks reach the assistant and the MCP server (dwsim_flowsheet_degrees_of_freedom, dwsim_explain_finding, explanations and learn-more links on every finding)
- [NEW] Dynamic rigorous column: quasi-steady vapor option (a stage keeps the vapor its free volume holds and passes the rest up within the step, stage pressures from the tray hydraulics top-down, the condenser drum at its bubble pressure), sub-steps of the integration step, holdup seeded at the level the weir passes the steady-state liquid rate with a half-full sump, tray coefficients calibrated to the steady-state pressure profile on request, stage temperatures and the sump level readable and monitorable
- [NEW] Fluent API: chart objects bound to a dynamics integrator, to a unit operation chart or to the chart collection, property tables, master tables, text notes and embedded pictures on the PFD (AddChart, AddPropertyTable, AddMasterTable, AddText, AddImage)
- [NEW] Dynamic rigorous column: startup from an empty column (Start Empty, initial pressure, temperature and sump level, a minimum drum pressure for an inert blanket or a vent, tray weeping through the holes when the vapor cannot hold the liquid, a coolant temperature the condenser cannot cool below), stage vapor and liquid rates readable and monitorable (Stage_VaporFlow_i, Stage_LiquidFlow_i)
- [NEW] Operator Training Simulator extender (Operator Training menu, Patreon level 3): instructor station (speed factor, freeze, step, snapshots, backtrack, journal of alarms and operator actions, scenarios stored in the flowsheet, tolerant stepping), operator panel with equipment faceplates and alarm banner, malfunction catalogue (valve stuck / fail open / fail closed / passing, pump trip, fouling, duty loss, sensor, power and instrument air failures), Transmitter unit operation (span, lag, dead time, noise, failure modes), operator screens designed on the drawing surface (equipment symbols with live values, pipes coloured by state, ISA-5.1 bubbles and signal lines, trends, buttons, navigation), alarm summary with acknowledgement, interlock logic (SIS) with first-out and bypass, exercise objectives with live scoring and a report, OPC UA server, instructor and operator stations in separate processes, and a pressure-flow network solver for the streams between valves and around mixers and splitters
- [NEW] DWSIM Assistant builds and checks an Operator Training case (dwsim_ots tools on the assistant bridge): surveys the file with a checklist of what is missing, adds gauges with alarm limits, controllers and transmitters, writes interlocks and scenarios with scheduled faults and objectives, builds a first operator screen from the flowsheet, and runs a scenario without a trainee (optionally with scripted operator actions) to measure the alarm times and score the exercise; other extenders can answer assistant routes the same way (/api/ext/<prefix>/)
- [NEW] Advanced Heat Exchanger (Patreon): kettle reboiler option (TEMA K shell). The shell side is a boiling pool at one temperature with no baffles (nucleate boiling by Mostinski on the bundle, natural convection before the pool boils); the kettle shell around the bundle is sized for the liquid level above the tubes, the vapor space and the vapor velocity on the free surface, with the weir height, the liquid inventory and the heat flux against the critical heat flux of the bundle (Mostinski with the Palen and Small bundle factor); Design mode takes the vapor fraction the column asks for and adds tubes when the flux limit, not the duty, sets the area
- [CHG] Rigorous column stages are numbered 1 to N from the top, the condenser being stage 1 and the reboiler stage N, and the numbering follows every change of the stage count; streams are attached to stages by ID, so renaming or renumbering never moves a feed, and reducing the number of stages keeps the stages that carry feeds, draws or duties
- [CHG] Dynamic rigorous column, quasi-steady vapor: the reboiler stage is the sump (it keeps its liquid, takes the duty and gives the bottoms product), so a reboiler with no liquid return does not boil dry while the sump holds liquid
- [CHG] PID controller: no integration while the output sits beyond a limit (conditional anti-windup)
- [CHG] Pump in dynamic mode: Rated Speed property, the dynamic pressure rise scales with (current speed / rated speed)^2; valves accept a locked stem and a minimum opening at run time
- [CHG] CAPE-OPEN registration carries the full author name and the dwsim.org URLs
- [CHG] Offline help regenerated from the current User Guide; tutorials site gains a Fundamentals track and an Operator Training section (English and Portuguese) with three sample plants and their scenario packs, an instructor kit, example reports, a Python batch runner and a FAQ; the User Guide gains an Operator Training Simulator chapter
- [FIX] Reactors (conversion, equilibrium, Gibbs, CSTR): the extent and conversion properties of a reaction whose name carries an underscore threw an index error in property tables and property lookups
- [FIX] Adjust and specification blocks were reported as having no target on every check; the recycle estimate rule read a tolerance instead of the outlet flow
- [FIX] FluentAPI: a mass flow set before the composition was replaced by 1 mol/s when the composition was applied
- [FIX] Cross-platform UI: the Inspector toggle on the toolbar now shows the saved setting (it started unchecked while the inspector was on, which made every solve sequential and traced: about ten times slower); the inspector is off by default, and the solver gives parallel processing back after an inspected run
- [FIX] Dynamic rigorous column: the condenser and reboiler duties never reached the stages (collected from the wrong dictionary, referenced by a placeholder), the condenser duty entered with the wrong sign, a negative pressure difference between stages produced NaN vapor flows that the validity check let through, and the rate limiters could never leave zero
- [FIX] Material stream Subtract conserves enthalpy (the remaining holdup kept its specific enthalpy and boiled without end in the dynamic column); IsValidDouble rejects NaN and infinity
- [FIX] Dynamic rigorous column: products and side draws leave with the state of the holdup phase they are drawn from and never more than it holds; the vapor a stage sends up is what arrived to it in the sub-step plus a slow inventory correction (the rate limiter piled vapor on the trays and released it as a pressure surge); a pressure-enthalpy flash of a holdup on its bubble point that comes back as vapor is put back on the liquid side; the sump liquid head on the bottoms outlet was zero
- [FIX] Classic UI: closing a document tab of the dock panel goes back to the tab that was active before it (the PFD most of the time) instead of a neighbouring tab
- [FIX] Property packages in the "Experimental Liquid Cp" enthalpy mode: the vapor enthalpy and entropy below the normal boiling point added the ideal gas heating from 25 C on top of the liquid heating to T and the vaporization at T, counting the sensible heat twice (latent heat of water at 62 C came out 2424 kJ/kg against 2353 from the steam tables, evaporator duties 3 % high)
- [FIX] Liquid density: the physical-bound guard added in 10.2.4 used the Peng-Robinson covolume as the limit, which real water exceeds, so every water stream got the equation-of-state density instead of the experimental one (Raoult's Law: 0.6 kg/m3, an ideal gas; PR: 815 kg/m3; SRK: 724 kg/m3, against 971.8 at 80 C); the bound now comes from the critical volume and the fallback only stands for a liquid-like root
- [FIX] PID controller in manual: the manipulated value typed by the operator (control panel editor, OTS faceplates, OPC UA) was overwritten with the valve's current position at every step, so a manual output never reached the valve
- [FIX] AI Assistant: the flowsheet bridge on localhost:5002 accepted connections but never answered when another process held the port; the bridge is started from ownership and a held port gets its own message (#84)
- [FIX] Advanced Heat Exchanger Design mode stopped on "Too many tubes for this shell" on every run: the bundle diameter it sized for the tube count missed the 4/pi factor of the count rule the geometry check applies
- [FIX] External unit operations created without the interface (automation, fluent API, MCP server) had no connection ports: the graphic built its connectors before its owner was set
- [FIX] Advanced Heat Exchanger: the heat duty was shown and exposed as a property 1000 times too large (calculated in W, converted as if it were kW); the outlet streams were right

Version 10.2.8

- [NEW] Vessel Depressurization (Blowdown) tool on the Dynamics menu of both interfaces: orifice or valve blowdown, adiabatic, API 521 fire and isothermal cases, MDMT and hot-metal checks, plots and time series; validated against published blowdown data and documented in the user guide
- [NEW] Dynamic Separator/Tank: gas blow-by through the liquid outlet and liquid carry-over through the gas outlet from the nozzle heights, with a homogeneous outlet option for pipe blowdowns
- [NEW] Compound property editor on both interfaces: grouped properties with explanations, equation explainer with units and a try-it box, in-place apply with undo, linked JSON file with reload, save and diff, and a data validator
- [CHG] Dynamic Separator/Tank: internal energy balance (UV), wetted/dry wall split with conduction across the thickness, natural-convection film coefficients with a user factor, API 521 fire case, minimum fluid and wall temperature tracking; Minimum Pressure is a floor that keeps the level
- [CHG] Dynamic Valve: orifice bore and discharge coefficient with homogeneous-equilibrium choked flow (real gas, dense phase and flashing liquid); ISA forms with choking for valves given by Cv
- [CHG] Volume flashes (VT, VP, VH, VS, VU) solved by bracketed searches; pure compounds by bubble pressure and lever rule; compressed liquids on a consistent volume surface
- [CHG] Separator sizing window explains each parameter and which criterion set the diameter
- [CHG] Tools and Utilities menus sorted alphabetically after the extensions load
- [CHG] Cross-platform interface asks for confirmation before closing with simulations open
- [CHG] Dynamics Wizard checks the holdup volumes of heaters, coolers, exchangers, machines, reactors and column drums against the flow they carry, with separate targets for liquid and gas, sizes the flow conductance of heaters and exchangers from the steady-state pressure drop and that of machines as a small internal loss, and points out walls with no thermal mass
- [CHG] Cross-platform interface: the bottom panel (Log, Integrator Controls, Watch) opens shorter, leaving more room for the flowsheet and the editors
- [CHG] Cross-platform interface starts at a 0.90 scaling factor on a fresh install (Preferences, Scaling), so controls and text match the classic proportions
- [FIX] The Naphtali-Sandholm (simultaneous) method now solves a rigorous column with no condenser, such as a reboiled stripper or an absorber, instead of stopping at the first step (issue #74).
- [FIX] The Naphtali-Sandholm method no longer stalls on larger columns where its per-variable step limit changed the search direction, and the sample absorber now converges (issue #75).
- [FIX] A column converged by the Naphtali-Sandholm method is no longer rejected by the mass balance check over a trace compound that closed to the solver's own limit (issue #76).
- [FIX] The Naphtali-Sandholm method now accepts a condenser or reboiler heat duty as its specification (issue #77).
- [FIX] Adding a performance curve set in the Compressor or Expander editor no longer fails with an "item with the same key has already been added" error (issue #78).
- [FIX] In the cross-platform material stream editor, the blue highlight follows the flow that is specified (mass, mole or volume) instead of staying on the mass flow.
- [FIX] A pressure-enthalpy flash of a vapour at its dew point could hang the simulation in the Brent fallback of the nested-loops solver
- [FIX] Volume-entropy flash summed enthalpies and was unreachable through the property package
- [FIX] Dynamic valve with a two-phase inlet passed 3600 times the flow (kg/h taken as kg/s)
- [FIX] Relief valve data-table opening curve interpolated the wrong column
- [FIX] Equilibrium reactor stopped at its starting point when a tolerance of 1 was stored in the file; such tolerances are reset with a warning (issue #79)
- [FIX] Vertical separator sizing ignored the length-to-diameter ratio when the liquid holdup set the diameter (issue #80)
- [FIX] Compound data: NIST groups accumulated across save and load; undo of a compound edit did not reach the streams; ChEDL solid density was never assigned
- [FIX] Cross-platform splash screen left a wide gap after each patron's emoji (fallback font mapped the space)
- [FIX] Cross-platform compound editor scrollbar clipped the middle column text
- [FIX] Cross-platform interface scaling factor changed only the fonts; text boxes, drop-down lists, spinners, buttons, tabs, menu bar and toolbar now follow it, and the Scaling Factor field steps by 0.05
- [FIX] Cross-platform splash screen centered the patrons list instead of starting it at the top

Version 10.2.7

- [CHG] The MCP server accepts a --python-path option, and a DWSIM_PYTHON_PATH environment variable for containers, so a Python Script unit operation can run on a headless server. The Python-path error message now names the distribution folder on Windows and the shared library file on Linux and macOS.
- [CHG] The /api/check endpoint reports the open simulation's name and file path.
- [FIX] A rigorous distillation or absorption column using the bubble-point method no longer reports a wrong converged result on a wide-boiling mixture: it now checks that the stage compositions have settled, not only the temperature and the vapour flow.
- [CHG] A rigorous column solved by the bubble-point method now retries with a smaller temperature step when it does not converge, which solves cold-feed stabilisers and similar columns that failed from an ordinary starting estimate. The step is also a column setting, Temperature Step Fraction (default 0.5), on the editor and the fluent builders.
- [FIX] A Recycle set to Global Convergence (Broyden) no longer corrupts its tear stream on the second solver pass, where the temperature, pressure and flow collapsed and the flow could go negative.
- [FIX] A vertical gas-liquid separator's height now accounts for the liquid residence time, so changing the residence time changes the calculated size.
- [FIX] Reopening a simulation saved by the cross-platform interface no longer shows blank panels (issue #72).
- [FIX] In the cross-platform interface the tab shows the flowsheet name and the title bar adds the full file path. Saving no longer replaces the name with the file name, and a new simulation shows "Untitled" until it is named or saved.
- [FIX] The Accept Changes button stays visible in the material stream composition editor when the editor pane is short.

Version 10.2.6

- [CHG] The reaction and reaction-set editors in the cross-platform interface were rebuilt to match the Windows ones: a dedicated editor for each reaction type with a live components-and-stoichiometry grid, a reaction-set editor, a two-panel reaction manager with import and export, and the reaction finder in the setup wizard.
- [CHG] The compound search in the setup wizard and the simulation settings now matches by chemical formula and CAS number as well as name, and ranks an exact match first, so typing a formula such as CO2 puts carbon dioxide at the top.
- [FIX] The calculated power of a compressor or expander no longer jumps erratically when the outlet sits on a phase boundary, such as a stream on the water dew point: the pressure-entropy flash now stays on the physical branch, so the power varies smoothly through the phase change.
- [FIX] A near-boiling flash at high pressure, such as a compressor or plug-flow reactor outlet, no longer jumps to a spurious all-vapour temperature: the pressure-enthalpy flash now stays on the physical branch.
- [FIX] A number is now read with either a dot or a comma as the decimal mark regardless of the operating system regional format, which fixes misread values on macOS and on Windows on ARM (discussion #67).
- [FIX] A utility material stream can now be connected to the utility fluid inlet of a Plug-Flow Reactor or a CSTR in the Windows editor: the connection dropdown was wired to the main process inlet, so the stream chosen as the utility fluid was attached as the reactor feed instead (issue #70).

Version 10.2.5

- [NEW] PC-SAFT now handles polymers. A polymer's chain length grows with its molar mass (m = (m/M)·Mn), and fourteen polymers ship with parameters (polyethylene, polypropylene, polybutene, polyisobutene, polystyrene, poly(vinyl acetate), silicone, several acrylics, polybutadiene and poly(ethylene glycol)), along with many more solvents. Poly(ethylene glycol) is modelled as a hydrogen-bonding polymer. Any built-in polymer can be picked from the compound list by entering its molar mass. You can compute polymer-solvent phase behaviour, including a polymer solution splitting into a lean and a concentrated liquid, and the model is checked against published polymer cloud-point curves.
- [NEW] Density, viscosity, thermal conductivity and surface tension of a phase containing a polymer come from the equation of state and the compound data, averaged by mass so a trace polymer is not lost.
- [NEW] A new Polymer Characterization tool on the Tools menu splits a polydisperse polymer into pseudo-components along a Schulz-Zimm or log-normal distribution, matching its number- and weight-average molar mass, which the flash then fractionates into two phases.
- [NEW] PC-SAFT models random and alternating copolymers. Build one from two repeat units in the Polymer Characterization tool (composition, sequence, molar mass); it reuses the homopolymer parameters and takes part in vapour-liquid and liquid-liquid equilibria, with phase behaviour between the two homopolymers.
- [NEW] A new Free-Radical Polymerization Reactor for one or two monomers, solved by the method of moments. It reports conversion, number- and weight-average molar mass, polydispersity and (for two monomers) the copolymer composition from the terminal Mayo-Lewis model. The same vessel runs as a stirred tank, a plug-flow or batch reactor (which shows the copolymer composition drifting as the more reactive monomer depletes), a semibatch reactor whose metered feed holds the composition constant, or in dynamic mode for the transient trajectory. It includes chain transfer, the Trommsdorff gel effect and an isothermal or adiabatic energy balance, and emits the polymer as one compound or as a real molar-mass distribution of cuts.
- [NEW] The cross-platform interface adds a "Support DWSIM and become a Patron" button in the menu bar that opens the Patreon membership page.
- [CHG] PC-SAFT is more reliable and faster. The density is found by searching the physically valid range, so it lands on the right liquid root at any composition, and the density and fugacity routines run several times quicker. It now works with fugacity in log form throughout, so very long-chain molecules (whose fugacity coefficient is otherwise too small to represent) are handled correctly.
- [CHG] Polymer liquid-liquid splits now converge by minimizing the two-phase Gibbs energy, which steers away from the false "single-phase" answer that a narrow polymer miscibility gap used to trap the solver in. The two liquids are told apart by mass fraction, and the calculation reports its best split instead of failing when a case is slow to settle.
- [CHG] Enthalpy, entropy and heat capacity of any mixture containing a polymer or a hydrogen-bonding compound now come from the PC-SAFT model itself rather than the Lee-Kesler correlation, which cannot represent a polymer or hydrogen-bonding; other mixtures are unchanged.
- [CHG] The polymer segment-per-mass ratio and association scheme can be edited for PC-SAFT in both the Windows and cross-platform package editors, and the cross-platform compound lists are grouped by chemical family like the Windows editor.
- [CHG] The simulation setup wizard hides the reaction panel when the flowsheet has no reactions.
- [CHG] The user guide now documents the PC-SAFT polymer models: the segment model and parameters, hydrogen-bonding association, polydispersity (Schulz-Zimm and log-normal via the Polymer Characterization tool), copolymers, and the validation data.
- [CHG] A polymer solution can now be flashed vapour-liquid to strip its solvent (devolatilization, or concentrating an aqueous polymer): the non-volatile polymer stays in the liquid and its whole feed is conserved. A dedicated PC-SAFT flash chooses automatically between the solvent boiling off and the solution demixing into two liquids, and converges hydrogen-bonding solutions such as poly(ethylene glycol) in water that an ordinary flash cannot.
- [CHG] Flashes of mixtures with hydrogen-bonding compounds or polymers run about six times faster, from concrete data types and cached association parameters, with unchanged results.
- [FIX] Changing the object a level gauge, analog or digital gauge, switch, input, or PID controller reads no longer crashes DWSIM (issue #61).
- [FIX] A PID controller placed on the flowsheet before its controlled and manipulated objects are set no longer prints an "Object reference" error next to its icon (issue #61).
- [FIX] PC-SAFT left out the association between unlike molecules, so a mixture of two hydrogen-bonding compounds (such as water with an alcohol or with poly(ethylene glycol)) behaved as if each only associated with itself. It is now included, and interaction parameters ship for water with methanol, ethanol and 1-propanol. Results for such mixtures will change.
- [FIX] The separator sizing tool now finds its feed on whichever inlet port it is connected to, mixes multiple inlets, and counts every attached liquid outlet.
- [FIX] The compound-amount grid on a material stream editor is corrected on the cross-platform build.
- [FIX] A polymer cloud-point separator no longer shows vapour at its inlet and none at its outlet under the same conditions: above the solvent critical pressure the flash could split off a spurious vapour that is really the second liquid, which it now leaves to the liquid-liquid flash.
- [FIX] A phase envelope no longer overflows and fails to draw its bubble line at a cryogenic starting temperature; the bubble curve is now seeded from an ideal estimate at the actual conditions.

Version 10.2.4

- [NEW] MCP Server and Assistant API: set up and read any unit operation, including Recycle, Energy Recycle, Spec and Adjust, using whatever name you know a property by, and read its results back.
- [NEW] MCP Server and Assistant API: start and steer a dynamic simulation, and ask what is wrong with a flowsheet without solving it.
- [NEW] Object palette: a third-party unit operation (a DLL in the unitops folder that isn't part of the base or Patreon edition) gets its own section, named after the developer or suite it belongs to, on both interfaces.
- [NEW] Pipe network: it can take part in a dynamic simulation, re-solving in steady state at each pressure-flow step against the boundaries of that moment, with a re-solve rate, a fail mode and a time limit per step (higher subscription tier).
- [NEW] Pipe network: the valve opening, choke bean, ESP frequency, pressure-control-valve setting and gas-lift casing pressure ease toward a new command with a first-order lag and dead time, instead of jumping to it.
- [NEW] Pipe network: every block publishes its properties to the flowsheet as "<block>: <property>", so a PID can read a node pressure and drive a valve opening.
- [NEW] Dynamics Wizard, on both interfaces: it tells you what stands between a converged flowsheet and a dynamic run, suggests a value for each item, and sets up the integrator, schedule and monitored variables for you.
- [NEW] Pipe network: a dynamic sample, a water main feeding a break tank through a pressure-reducing valve, with a controller holding the tank level by moving the valve.
- [NEW] Pipe network: a pressure-temperature property table for a fixed composition. The branch reads a tabulated flash (vapour fraction, phase densities, viscosities, enthalpy and per-compound phase compositions) instead of flashing at every step.
- [CHG] Salt precipitation: the solid-liquid flash now uses a solubility product for salts, the outer loop stops re-dissolving what it precipitates, and dissolved salts stay in the pressure and vapour-fraction flash.
- [CHG] PID controller: an optional span on the manipulated variable scales the output around a bias, for a loop whose two variables differ in unit and size.
- [CHG] Pipe network: the compositional outer loop stops once it stops improving and returns its most consistent pass, cutting the well cases to about a third of the time.
- [CHG] Automation interface: a flowsheet you open through it can be handed the repaint callback the solver uses, so a host program can colour objects by status while a solve runs.
- [CHG] Pipe network: an option solves each pipe on two grids and cancels the leading discretisation error, reaching a converged answer for about twice the cost (off by default).
- [CHG] Pipe network: the nodal solver uses an analytic Beggs-Brill pressure-drop gradient, so multiphase branches converge with fewer correlation evaluations.
- [CHG] Pipe network: an option relaxes each pipe's energy balance by Wegstein's method, reaching the same answer in far fewer passes on pipes that exchange heat (off by default).
- [CHG] Pipe network: the default pipe temperature tolerance is now 0.01 K, was 0.1 K.
- [CHG] Pipe network: a compositional pipe also re-flashes based on how far the fluid has travelled, not only on a step count.
- [CHG] Pipe network: a branch can read tabulated fluid properties instead of flashing, and stops using the table when it isn't saving time.
- [CHG] Pipe network: the pipe flash and energy-balance settings sit on the network property list, next to the tolerances and iteration limits.
- [FIX] Cross-platform editors: a decimal like 0.965 was read as 965 where the locale uses a period as the thousands separator, corrupting the composition. Numbers are now parsed without a thousands separator.
- [FIX] Peng-Robinson and SRK: near the critical point the liquid root could fall at or below the covolume and give an impossible liquid density. The physical root is now chosen above the covolume with a density limit, and the trivial single-phase answer is rejected (issue #40).
- [FIX] Distillation: a column with no pressure drop set left its stage pressures at zero and would not solve. They are now filled in from the condenser and reboiler pressures (issue #38).
- [FIX] Vapor Compression Chiller: the saturated vapour and liquid states come from the vapour-fraction flash on a molar basis, and the shaft power is written to a connectable shaft port that takes a duty specification.
- [FIX] Fired Heater: it fires for the duty you ask of it, writes the resulting fuel flow back to its fuel stream, and no longer rejects the geometry it ships with.
- [FIX] Fired Heater: a burner running well below its surface area no longer fails with a NaN flue-gas temperature; no section can absorb more heat than the fuel releases.
- [FIX] Advanced Heat Exchanger: Simulation mode now solves for the exchanger's own duty.
- [FIX] Refining unit operations: outlet temperatures and mass balances close, and the duty ports are connectable.
- [FIX] Neutralization reactor: its energy balance closes.
- [FIX] Precipitation reactor: it no longer invents a sludge stream, and the reordering of its solid outlet was dropped.
- [FIX] Zeolite adsorber: the raffinate now carries the feed pressure instead of its enthalpy.
- [FIX] Restriction orifice: it iterates on the flow it is solving for.
- [FIX] Air Cooler 2: an internal name-resolution error is fixed.
- [FIX] Material and energy stream switches report an unset routing expression instead of failing silently.
- [FIX] Pipe network: loading a saved network fills it in cleanly instead of piling up duplicate blocks, a boundary that ran backwards is re-set, and a newly added block gets its connectors.
- [FIX] Cross-platform interface: the Equipment Database catalog import dialogs stay attached to the main window.
- [FIX] A simulation saved by a host program that never used the spreadsheet could not be reopened.
- [FIX] Anaerobic Digester (ADM1-Full): an impossible feed rate is refused instead of settling into a meaningless steady state that still claims to have converged.
- [FIX] Pipe network: compositional networks that would not converge now do. Relaxation follows the residual, Beggs-Brill gets a holdup clamp and a transition-inclination correction, and a flow rate the pipe cannot handle is approached through a smooth barrier.
- [FIX] Pipe network: a boundary running against the way it's drawn is refused before anything is written, so a rejected solve leaves the flowsheet untouched.
- [FIX] Pipe network: the critical (sonic) choke transition is smooth instead of a kink the solver couldn't follow.
- [FIX] PID controller: a controller driven from automation, or restored from a file whose editor was never opened, now resolves the object it manipulates.
- [FIX] Phase envelope: a package with no analytical critical point, or an envelope whose bubble and dew curves don't meet, falls back to the pseudo-critical point instead of failing.
- [FIX] An empty object entry in an older file no longer costs the whole flowsheet its objects and connections.
- [FIX] Cross-platform interface: editor rows that were hard to read on the dark theme.
- [FIX] Welcome screen: the FOSSEE flowsheet listing is fetched over https.
- [FIX] Splash screen: fonts come from the system message-box font.
- [FIX] Cross-platform interface: the editors' "Linked to" row shows the spec or adjust attached to the object, as on Windows, and is hidden when there is none.
- [FIX] Windows interface: dragging objects from the palette froze DWSIM after a few drags (a graphics-handle leak, "A generic error occurred in GDI+"). The drag cursor is built once now (issue #44).
- [FIX] Pipe network: compositional results move with this release's liquid-density correction. Every compositional sample was re-solved and now matches the engine, with rates shifting by up to 16%.
- [FIX] Anaerobic Digester (ADM1): a fixed outlet temperature now drives the biochemistry, acid-base equilibria and gas transfer, which used to run at the feed temperature whatever the Thermal Mode said.
- [FIX] Property packages: a compound with no valid heat of vaporisation (a normal boiling point above its critical temperature, or a NaN from a bad critical pressure) no longer poisons mixture enthalpy and drags a mixer outlet to the enthalpy datum temperature.
- [FIX] Pipe network: a stuck compositional solve no longer reports itself converged; the outer loop now also requires the inner solve to converge, and the choke exposes a Critical Flow Ratio.
- [FIX] Pipe network: a critical (sonic) branch switches regime in the solver (rate held at the critical value, energy equation dropped) instead of being pushed back by a penalty.
- [FIX] Pipe network: the direct-evaluation vs surrogate choice is fixed for the life of a warm start, so a network returns the same result every solve.
- [FIX] Mixer: an inlet with zero mass flow (the empty phase of an upstream split, for instance) no longer fails the mixer with a NaN-enthalpy error; it is skipped (issue #45).
- [FIX] Python Script: the Python 3 standard library is bundled and on the search path, so a Python Script unit operation and flowsheet scripts can import stdlib modules like pathlib and json on every platform (issue #46).
- [FIX] Spreadsheet: a cell reading a property or another cell no longer shows a stale or zero value on first open; the sheet recalculates once its data and custom functions are in place.
- [FIX] OPC-UA Client plugin: it opens again instead of failing to find one of its own files; DWSIM now looks in the plugin's own folder (plugins/opclibraries) for its private dependencies.
- [FIX] Dynamic simulation: the dynamic-mode property window opens for a tank, gas-liquid separator, reactor, distillation column or pipe instead of failing to open (issue #49).
- [FIX] Dynamic simulation: clicking a monitored variable in the integrator settings no longer crashes the cross-platform interface (issue #50).
- [FIX] Cross-platform interface: changing the manipulated or controlled object of a controller no longer crashes DWSIM (issue #48).
- [FIX] Pipe network editor: the temperature and pressure tolerance fields were swapped in their boxes; the stored values are worth checking in simulations saved earlier.
- [FIX] Pipe segment: no heat transfer was reported, and the increment stopped iterating, where the fluid crossed the ambient temperature along an increment.
- [FIX] Pipe network: the nodal solver's outer loop compared temperature against a pressure tolerance; a gas condensate now returns the same answer when solved repeatedly.
- [FIX] Phase envelope: the dew line no longer draws a spurious spike past the critical point, seen on an equimolar methane/ethane mixture with Peng-Robinson 1978.
- [FIX] Cross-platform interface: an active toolbar toggle (Flowsheet Calculator Active, Simultaneous Adjust Solver) no longer hides its icon.

Version 10.2.3

- [NEW] Anaerobic Digester (ADM1-Full): a feed-alkalinity input, so a buffered substrate such as manure sets the charge-balance pH and gives a methane-richer biogas.
- [NEW] Pipe network designer: a snap-to-grid canvas (on by default, saved with the network), property and master property tables on the canvas, and an Insert menu for the well and flow-control equipment.
- [CHG] Pipe network: the compositional nodal solver re-solves an edited network much faster, evaluating pipes directly on a warm start and only refining cold solves.
- [FIX] Anaerobic Digester (ADM1-Full): the substrate is built from its elemental formula and fed as a mix of carbohydrate, protein, lipid and inerts, so the conversion is realistic and its nitrogen leaves as ammonia instead of everything acting like fully-degradable carbohydrate.
- [FIX] Anaerobic Digester: hydraulic loading uses the total feed instead of the flashed liquid, so a slurry feed no longer gets an unrealistically long retention time.
- [FIX] A chemical formula with fractional atom counts is now read correctly, so a lumped biomass formula keeps its sulfur and the digester produces H2S.
- [FIX] Property package editor: clicking Configure on a CAPE-OPEN property package no longer crashes.
- [FIX] Compound Creator: the Standard Enthalpy of Formation label is no longer clipped.
- [FIX] Pipe network: cloning a non-empty network no longer throws, the network block and its boundary streams are laid out on the flowsheet, and editing a network property no longer overwrites a Source feed.

Version 10.2.2

- [NEW] Pipe network: a deviation survey (measured depth, inclination, azimuth) builds vertical, horizontal or directional tubing by minimum curvature, on the full pressure and temperature balance.
- [NEW] Pipe network: Fetkovich and Darcy radial inflow performance relations, alongside linear PI and Vogel.
- [NEW] Pipe network: gas-lift valve mechanics, the injection rate from Thornhill-Craver critical orifice flow through the valve port.
- [NEW] Pipe network: a Production Well template (reservoir, IPR, tubing, wellhead) on the designer.
- [NEW] Pipe network: seven new samples, a production well, wellhead choke, water injection, multi-well pad, pressure-reducing valve, pipeline pump stations and a gas-condensate well.
- [CHG] Pipe network designer: an equipment editor opens instantly, building its Results tab only when you look at it.
- [CHG] A refreshed User Guide and rebuilt offline help, generated from the built-in help system, including the pipe network chapter.
- [CHG] Pipe: Weymouth and Panhandle A/B single-phase gas pipeline pressure-drop equations, with a configurable pipeline efficiency factor.
- [FIX] Property tables and charts placed on a flowsheet now draw instead of showing an error.
- [FIX] Reaction Manager no longer fails when you add a component that isn't already in the reaction.
- [FIX] Pipe network designer: the Solve and Abort toolbar buttons are no longer oversized.
- [FIX] Pipe network designer (Windows): Ctrl, Shift and Alt reach the canvas again, restoring multi-selection and Shift-drag.
- [FIX] Distillation and absorption columns in dynamic mode: the column seeds its tray and sump holdups from the steady-state solution and no longer fails with a "needs to be (re)initialized" error.
- [FIX] Dynamic Properties and user-defined property editors no longer throw when opened and now list their properties.

Version 10.2.1

- [NEW] Pipe network: producing wells with a black-oil IPR (water cut and gas-oil ratio), gas-lift injection, an ESP/BCSS downhole pump and a critical-flow choke.
- [NEW] Pipe network: the real DWSIM hydraulic and thermal pipe editors embedded in each network pipe.
- [NEW] Pipe network: valves, a compressor, a bridge, a non-return valve and an inline separator handled by the nodal solver.
- [NEW] Pipe network: a nodal analysis plot (IPR vs VLP), a gas-lift allocation optimizer, well controls and field production-target allocation.
- [NEW] Pipe network: hydraulic profile plots, composite multi-pipe profiles, a bulk well table editor and a field production report in oilfield units.
- [NEW] Pipe network: flow-assurance checks for erosion, hydrates, wax appearance, asphaltene stability and Turner liquid-loading.
- [NEW] Pipe network: scaling and corrosion analysis tied to the segments, with a formatted report.
- [NEW] Pipe network graph tools: a tabbed chart/data layout with copy and export (PNG for charts, CSV for tables).
- [NEW] Black Oil Compound Creator with laboratory PVT calibration, on both interfaces.
- [NEW] Case Library tab on the welcome screen, next to FOSSEE, on both interfaces.
- [NEW] Cross-platform interface: a results report from the Results menu, grouped by unit-operation type, as HTML, CSV or plain text.
- [CHG] Windows installers offer to remove a previous version first, keeping your simulations, custom compounds and added extensions.
- [CHG] Vapour thermal conductivity is corrected for pressure with the Stiel-Thodos dense-gas method.
- [CHG] MCP Server: address simulation objects by tag, list their ids and canvas positions, and rename them.
- [CHG] The compositional pipe-network nodal solver is faster, using a response-surface model and a steadier outer loop.
- [CHG] Automatic and natural flowsheet layout orient objects along the flow and lay recycle loops out as a rectangle.
- [CHG] Cross-platform interface: one scaling factor sizes fonts, controls and menu icons together (issue #17).
- [CHG] Cross-platform interface: the docked object editor gets a close button and roomier rows.
- [FIX] Cross-platform interface: deleting a material stream releases its ports, removes the connection lines and takes it out of the inlet/outlet lists (#22, #24).
- [FIX] Cross-platform interface: undocking a panel no longer leaves it blank when it's docked again (#25).
- [FIX] Cross-platform interface: the DWSIM Assistant helper is closed when DWSIM exits (#23).
- [FIX] Cross-platform interface: connect mode joins two objects by clicking the source and then the target (#21).
- [FIX] Cross-platform interface: the property-package selector no longer adds a package on type-ahead, only when you deliberately pick one (#18).
- [FIX] Flash (PV/PH/PS): an unconverged temperature is rejected instead of flowing on as a misleading result; the PV flash starts near the dew point.
- [FIX] macOS: DWSIM no longer crashes on the embedded web view, and the assistant helper ships executable (#13).
- [FIX] Cross-platform interface: a tool opening a web page falls back to the system browser where there is no embedded view.
- [FIX] Extensions folder: an already-loaded extension isn't loaded a second time.
- [FIX] Steam Tables: a flash stays inside the range the correlations are fitted to.
- [FIX] Anaerobic Digester: the biogas composition splits CO2, NH3 and water vapour correctly.
- [FIX] Dynamic Heat Exchanger: the cell pressure is floored at the minimum pressure.
- [FIX] Cross-platform interface: the Script unit operation editor opens a script window, and Flowsheet.WriteMessage works from scripts.
- [FIX] Cross-platform interface: the Script Manager opens under the Semi theme, extension menu-bar buttons appear after a flowsheet loads, and the sample scripts run on Python 3.
- [FIX] Pipe network: electrolyte scaling and corrosion speciation corrected.
- [FIX] Pipe network: solve gating, translated property names, zoom-to-fit at any display scaling, and Results filled in on every block after the solve.
- [FIX] Pipe network: boundary streams attach to the block ports, a profile-plot crash is fixed, the solver shows live progress, and networks saved without the interface reload.
- [FIX] Pipe network nodal solver: a full Newton step is required before it calls itself converged, and the control-valve loop tolerance was tightened.
- [FIX] Membership: the higher of the cached and live subscription level is honoured (issue #26).
- [FIX] Missing biomass and extra compounds restored in the shared distribution content (issue #28).
- [FIX] Cross-platform interface: the master property table editor keeps its object and property selection.

Version 10.2

- [NEW] Cross-platform interface: property tables, master tables, spreadsheet tables, charts, text blocks, rectangles, buttons and pictures can be placed on a flowsheet and configured.
- [NEW] Cross-platform interface: utilities can be attached to a flowsheet object, and a simulation that already has them keeps them on opening.
- [NEW] Cross-platform interface: the DWSIM Assistant opens docked to the right, loads from the program folder and starts its server in the background, with its button on the menu bar.
- [NEW] Cross-platform interface: manage your compound databases from the welcome screen, adding, creating, removing databases and viewing or deleting their compounds.
- [NEW] Cross-platform interface: backup copies are offered back at startup when the previous run did not close normally.
- [NEW] Assay Manager: assays saved and loaded as XML, with the old binary format still read.
- [NEW] The Forced Solids tab is back on the advanced property package editor, next to Property Overrides.
- [NEW] Cross-platform interface: the Natural Gas Properties and Heat of Combustion Calculator plugins are back, on the Plugins menu.
- [CHG] IPOPT is now a managed solver shipped with DWSIM, checked against the native library over five thousand problems.
- [CHG] The Gibbs reactor initial estimate is solved by a managed simplex instead of the native lpsolve55.
- [CHG] Petalas-Aziz two-phase pressure drop is converted from a native library to managed code.
- [CHG] Automation and Fluent API: column specification types accept their common spellings.
- [CHG] Gibbs reactor: the optimiser stops once the answer is good enough, instead of chasing a tolerance no solver reaches.
- [CHG] The Reaktoro property package and Gibbs reactor call Reaktoro 2 directly; no Python distribution is needed any more.
- [CHG] CoolProp is updated to 8.0.1 and available on Linux and macOS, x64 and ARM, not only x64 Windows.
- [CHG] CAPE-OPEN: the state a host simulator saves for an embedded DWSIM component is now XML instead of a binary format.
- [CHG] PFR and CSTR: rate expressions are compiled once per calculation instead of at every integration step; the methane steam reforming sample solves in 0.17 s instead of 11.0 s.
- [CHG] Property correlations, kij expressions and equilibrium constants written as text are compiled once instead of at every evaluation.
- [CHG] Cross-platform interface: extenders, unit operations, property packages and plugins are read from the program folder, as on Windows.
- [CHG] Cross-platform interface: text boxes, combo boxes, spinners and check boxes match the height of the Windows fields.
- [CHG] Cross-platform interface: the compound search ranks matches by similarity so the exact name comes first, selects the best match, and adds it on Enter.
- [CHG] Cross-platform interface: it uses the native system font (Segoe UI on Windows, San Francisco on macOS) for sharper text.
- [CHG] Patreon benefits bar: an Annual Membership option, and the join buttons hide once a valid key is verified.
- [FIX] A product of a CAPE-OPEN unit operation was re-flashed by the flowsheet property package, throwing away the phase split the unit had computed.
- [FIX] Object editors were cut off on a display set above 96 dots per inch; the distillation column stage table was the most visible case.
- [FIX] A flowsheet opened from the desktop on macOS started DWSIM with nothing loaded and reported an unsupported file.
- [FIX] Peng-Robinson, PR78 and SRK: the lowest-Gibbs root could settle on a root below the covolume, which describes no real state.
- [FIX] CAPE-OPEN property packages could not drive a plug flow reactor, and a simulation saved on one silently reopened on a different property package.
- [FIX] Peng-Robinson, PR78 and SRK: the compressibility factor was always taken from the smallest root of the cubic, so a gas could be reported as a liquid.
- [FIX] Equilibrium reactor: only the activity and fugacity bases converged; every other basis reported zero conversion, and the concentration bases were rejected outright.
- [FIX] Heat exchanger: property overrides were ignored in the internal iterations, so the two sides of the energy balance disagreed.
- [FIX] Compound creator: the regression of vapour pressure and liquid viscosity started from a guess that overflows outside room temperature.
- [FIX] Shell and Tube heat exchanger: the number of shells in series was ignored by the area and the LMTD correction, so adding shells changed nothing; simulations with more than one shell will now report a higher duty.
- [FIX] Heat exchangers: the heat exchange profile was drawn for the maximum possible duty, so the Minimum Internal Temperature Approach read zero on every exchanger; it now follows the actual duty and is signed.
- [FIX] CAPE-OPEN: DWSIM released the stream belonging to the simulator hosting it, which could corrupt the host program.
- [FIX] CAPE-OPEN: a property package saved by a host could never be loaded back; the save and the load disagreed on where the data was.
- [FIX] CAPE-OPEN: a hosted property package was never sent the Terminate call the standard requires, and its interaction parameters were not saved.
- [FIX] CoolProp packages: a property asked for outside the accepted range ended the calculation instead of extrapolating.
- [FIX] CoolProp incompressible mixtures: the solvent vapour viscosity returned the liquid value, thirty times too large.
- [FIX] Binary phase envelope: the dew curve dipped below the bubble curve on heteroazeotropic systems.
- [FIX] PRSV2, PRSV2-VL, Lee-Kesler-Plocker, Chao-Seader and Grayson-Streed: stream enthalpy and entropy were missing the ideal-gas part, so energy balances and PH/PS flashes were wrong; existing simulations on these packages will report different, correct temperatures.
- [FIX] Dew point calculations could return the metastable liquid branch on partially miscible systems.
- [FIX] Water Electrolyzer: waste heat was added as a power instead of a specific enthalpy, overstating the temperature rise.
- [FIX] Shell and Tube heat exchanger: switching to Fouling Factor Calculation discarded the specified outlet temperatures.
- [FIX] Heat exchanger with steam tables on one side: the maximum duty came out negative and the exchanger did not calculate.
- [FIX] Steam Tables (IAPWS-IF97): states above 1073.15 K returned an impossible enthalpy instead of being refused.
- [FIX] Dynamic simulation: event transitions other than Step ended the run with a null-character error.
- [FIX] Dynamic simulation: the historian time slider could not restore a recorded state.
- [FIX] Flowsheet Unit Operation: a sub-flowsheet that failed to load reported an unrelated error later.
- [FIX] Control Valve: the opening table was read against the opening column, so the tabulated Kv was ignored.
- [FIX] Cross-platform interface: the phase envelope dew curve drew a stray segment far past the critical point instead of ending there.
- [FIX] Cross-platform interface: the phase envelope failed with "B = infinity" for mixtures whose compounds have no fusion temperature.
- [FIX] Cross-platform interface: external unit operations (bioreactor, anaerobic digester) could not be added from the palette or the context menu.
- [FIX] Cross-platform interface: premium, refining and biochemical unit operations were scattered across the generic palette sections instead of their own.
- [FIX] Cross-platform interface: the compressor and expander performance-curve editor did not open on the expander and could not create curves.

Version 10.1

- [NEW] Implemented analytical derivatives for PR, PR78, SRK, NRTL, UNIQUAC, UNIFAC and other thermodynamic models
- [NEW] Analytical true critical point for cubic equations of state (PR, PR78, SRK, PRSV2)
- [NEW] Liquid-liquid equilibrium region (binodal, spinodal and consolute point) on the binary phase diagram
- [NEW] Anaerobic Digester: sulfur balance and H2S in biogas exposed in the editors and Fluent API
- [NEW] Electrolyte NRTL and Extended UNIQUAC: vapour-liquid equilibrium, so absorbers and strippers can be solved on these packages
- [NEW] Biomass Compound Creator: sulfur in the elemental formula, carried into the molar weight, the degree of reduction and the shipped biomass compounds
- [NEW] BioReactor: sulfur carrier compound closes the sulfur balance across the growth stoichiometry
- [NEW] Anaerobic Digester (ADM1-S): kinetic sulfate reduction with four sulfate-reducing populations competing with the methanogens, and H2S inhibition
- [CHG] Pump performance curves can now be scaled to the operating speed through the affinity laws
- [CHG] Liquid-liquid flash: spinodal seeding and Newton acceleration near the critical solution temperature
- [CHG] Analytical derivatives wired into the Electrolyte NRTL, Extended UNIQUAC and Glycol packages; sour-water stripper solves in about a third of the time
- [CHG] Analytical temperature derivatives for PRSV2-VL, Chao-Seader and Grayson-Streed
- [CHG] Electrolyte speciation about three times cheaper per call, with a warm start from recent solutions
- [CHG] Newton solver: line search now requires an Armijo sufficient decrease, instead of accepting a step that leaves the residual unchanged
- [FIX] Pump in Performance Curves mode: shaft power was zero when no power curve was supplied; flow rates outside the curve range are now rejected
- [FIX] Anaerobic Digester (ADM1 Full): integrator reached its step limit early and reported an early transient as steady state
- [FIX] Anaerobic Digester (ADM1): carbon and nitrogen balances did not close and pH inhibition left high pH uninhibited
- [FIX] Three-phase (VLLE) flash could stop before converging and mislabel the pressure/temperature outputs
- [FIX] Liquid-liquid flash failed to converge near and above the consolute temperature
- [FIX] Indicators (gauges): monitored value was passed to other blocks in SI units while labelled with the gauge display units
- [FIX] Equilibrium reactions: a Keq expression using Log(T), Exp() or Sqrt() silently evaluated to K = 1
- [FIX] Absorption column: top product was accounted for as a liquid distillate, so the closing mass balance rejected the solution
- [FIX] Absorption column: initial liquid traffic came from the feed connection order instead of the feed positions
- [FIX] Absorption column: steam-stripped columns did not converge; bottom-stage estimate and Sum-Rates temperature step corrected
- [FIX] Electrolyte NRTL and Extended UNIQUAC: equilibrium solver was missing the component balances, so speciation depended on initialisation
- [FIX] Electrolyte NRTL: activity coefficients were evaluated at the composition last loaded instead of the one requested
- [FIX] Electrolyte NRTL: the shared activity model was read and written concurrently by parallel column stages
- [FIX] Sour Water: vapour enthalpy gave a negative heat capacity above about 500 K, and the pressure-enthalpy flash could settle above the boiling point
- [FIX] Electrolyte NRTL and Extended UNIQUAC: speciation could fail at a composition it had just solved, because each solution seeds the next one
- [FIX] Electrolyte NRTL and Extended UNIQUAC: pressure-enthalpy and pressure-entropy flashes aborted on a single unevaluable point, leaving column products uncalculated
- [FIX] Electrolyte NRTL and Extended UNIQUAC: the three speciation retry passes were not distinct, so retrying could not recover a failure
- [FIX] BioReactor: growth stoichiometry was solved per mole of substrate but applied per C-mol, so mass was created in proportion to the substrate carbon number
- [FIX] Biomass compounds: stored molar weights and degrees of reduction disagreed with their own elemental formulas
- [FIX] Equilibrium and Gibbs reactors: a Newton solve whose step had collapsed reported convergence and stopped the damping ladder from trying larger steps

Version 10.0

- [NEW] Fully-featured AI Assistant chat window and AI Insights/Troubleshooting tools
- [NEW] Enhanced Heat Balance model for Separator Vessel 
- [NEW] Supports loading of simulations in ZIP file format
- [NEW] Dynamic mode for Pipe Segment
- [NEW] Dynamic mode for Absorption Column
- [NEW] Pressure Safety Valve (PSV) Dynamic Unit Operation
- [NEW] Information Carrier logical op
- [NEW] Immiscible Liquids option for flash algorithms
- [NEW] Heat of Combustion plugin for Cross-Platform UI
- [NEW] Clock sync feature for Dynamic Integrator
- [NEW] Dynamic mode historian controls 
- [NEW] Display PID correction factors
- [NEW] Dynamic Properties editor overhaul (Classic UI)
- [NEW] New calculation algorithm for CSTR - old algorithm is still available as an option
- [NEW] Change Feed and Recycle Stream properties directly from the Material Streams table
- [NEW] Added new flowsheet information fields (Process Type, Process Description, Key Compounds, Reactants and Products)
- [NEW] Implemented Calculated MITA for Heat Exchanger (DanWBR/dwsim#902)
- [CHG] Redesigned file loading bar (Classic UI)
- [CHG] Distillation Column initial estimates show a message when no solution is available
- [FIX] Fixed Sensitivity Analysis utility solver not breaking on errors (Classic UI)
- [FIX] Fixed negative flow issues with PFR model
- [FIX] Fixed Co-current max heat exchange calculation in Heat Exchanger
- [FIX] #898: Crash coping Text Block (Cross-Platform UI)
- [FIX] #937: Rate and Advanced Kinetics Specification
- [FIX] #968: PressureDrop not varying with Internal Diameter and Length (Pipe UO)
- [FIX] #974: Steam Tables Package causes separation error in v9.0.5
- [FIX] #996: Mixer outlet specific enthalpy becomes zero when one inlet stream flow goes to zero
- [FIX] Fixed issues with Flowsheet UO
- [FIX] Fixed mass balance in reactors when volumetric flow is defined
- [FIX] Fixed Vessel inlet mass balance in dynamic mode
- [FIX] Fixed Conversion/Equilibrium reactor balance info
- [FIX] Fixed PH/PS flash error message
- [FIX] Fixed property units on indicators
- [FIX] Fixed displayed Vessel volume
- [FIX] Fixed an issue with the Valve dynamic model
- [FIX] Fixed issues with Steam Tables Property Package
- [FIX] Fixed kW to TR conversion
- [FIX] Fixed L to m3 conversion

Version 9.0.5

- Implemented Unit Operation state restore after error (Beta)
- Implemented Hydrocarbon solubility in water for Nested Loops Immiscible Flash
- Fixed an issue with Nested Loops Three-Phase Flash
- Fixed an issue with Bulk Petroleum Characterization Tool (Classic UI)
- Fixed an issue with Orifice Plate Unit Operation
- Fixed issue with Flowsheet Unit Operation
- Fixed issue #875: Conversion and Concentration Profile Tab missing from Results Section in PFR
- Fixed issue #801: Buttons in Element Matrix editor is missing
- Fixed issue #887: Error running a flowsheet block that uses a kinetics reaction script
- Fixed issue #893: Option to Change Integration Step/ODE Solver Volume Step for PFR in macOS/Windows Cross Platform OS is not available
- Other minor fixes and UI enhancements

Version 9.0.4

- Added ft3/h to volumetric units (#862)
- Fixed an issue with bubble/dew point calculation
- Fixed saving on close behavior (Classic UI)
- Fixed custom calculation order behavior (Classic UI)
- Fixed Property/Master Table configuration not being saved on macOS (#860)
- Fixed crash on macOS when adding objects to PFD (#858)

Version 9.0.3

- Added Shortcut column Height and Diameter calculation
- Distribute waste heat proportionally on water electrolyzer outlet streams (#838)
- Added missing Object Layout undo/redo
- Exposed outlet temperature on PFR (#806)
- Updated translations
- Fixed CAPE-OPEN UO crash on Linux/macOS (#837)
- Fixed issue #833 (wrong unit for condenser spec)
- Fixed issue #834 (PVF Flash spec issue/bug)
- Fixed issue #831 (Dynamic control Tank Level missing liquid level property)
- Fixed Dynamic Integrator input issue (Classic UI)
- Fixed PFR profile exporting
- Fixed issue with mass balance in compound separator
- Fixed single-phase Flash
- Fixed image export scaling (CPUI)
- Fixed issue with Sensitivity Analysis utility (Classic UI)
- Fixed Flowsheet UO not stopping solver on errors

Version 9.0.2

- New: User-defined Systems of Units can be now renamed in Simulation Settings panel (Classic UI)
- New: Implemented new calculation modes for vessel unit op
- New: Expose PFR integration step
- New: Display NPSH Available for Pumps
- New: Material Stream list order by (Classic UI)
- New: Five-point stencil numerical derivatives for NL PV flash
- Changed: Property table UI redesign  (Cross-Platform UI) #752
- Changed: Remove backup files on user closing recovery window
- Changed: Redesigned layout of Kin/HetCat reaction editors (Classic UI)
- Changed: Flowsheet busy message; added TR as power unit
- Bugfix: Classic UI: Material Stream Component Results Transposed #761
- Bugfix: Need convert to SI for TC, PC and fix overriding MW calculation in Form FormBulkAddPseudos #764
- Bugfix: Cross Plateform UI Crash on no schedule launch #779
- Bugfix: Hot Fluid Flow Conductance in Heat Exchanger Dynamic Mode Properties #772
- Bugfix: Conversion reactor - output energy stream is editable #783
- Bugfix: Fixed issue with Spreadsheet solving

Version 9.0.1

- Bugfix: Crash then NRTL added as second properties package #751
- Bugfix: New floating windows placement on multi-monitor setup #747
- Bugfix: No conversion table after running the simulation  #746
- Bugfix: Crash the application when you click Help #745
- Bugfix: App crash right click on rectangle #742
- Bugfix: Can't select and open last opened file from recent list #741
- Bugfix: No cyrrilic fonts available #740
- Bugfix: Crash on Click Object Pallette Apple Silicon #739
- Bugfix: WPF rendering should be disabled in linux builds #737
- Bugfix: Cannot select an objects on flowchart #736

Version 9.0.0

- New: Cross-Platform UI overhaul + GTK 3 and .NET 8 support for Linux
- New: Pipe Segment model updates: added wall and insulation temperatures, absorbed radiation
- New: Import json compounds from File load items
- New: Implemented fixed chart limits for dynamic integrators (#697)
- New: Added CPUI editor for PID Controller #715
- New: Added CPUI editor for Input objects #715
- Changed: Optimized memory consumption
- Changed: Reworked Rigorous Column initial estimates editor controls (Classic UI)
- Changed: Recycle Op now defaults to legacy mode solving
- Bugfix: Nested Loops flash
- Bugfix: Rigorous Column stage naming
- Bugfix: Solver busy message
- Bugfix: Zedgraph file saving
- Bugfix: Thermal conductivity does not accept copy paste from excel #695
- Bugfix: Fixed issue with CO2 equilibrium calculations
- Bugfix: Fixed chemeo error message
- Bugfix: Mass Flow Rates Mismatch in PFR -Inlet and Outlet Mass Flow Rates are Different #726
- Bugfix: Copying Element in the flowsheet #698
- Bugfix: Fitting Loss for Elbows/Bends #708
- Bugfix: Carbon Dioxide Bug and JT data #717
- Bugfix: Compound separator produces negative molar flow #713
- Bugfix: Excel Add-In: Can't select a Flash Algorithm / Can't configure flash algorithms settings #700

Version 8.9.0

- Cross-Platform UI overhaul + added GTK 3 and .NET 8 support for Linux
- Fixed a bug in Nested Loops flash
- Recycle Op now defaults to legacy mode solving
- Fixed solver busy message
- Reworked Rigorous Column initial estimates editor controls (Classic UI)
- Fixed zedgraph file saving
- Fixed rigorous column stage naming

Version 8.8.3

- Added spreadsheet object to Automation3 API
- Added MJ/h to heat flow units (#675)
- Updated IronPython version to v3.4.1
- Fixed Cantera Interop sample
- Fixed Biodiesel Combustion (Cantera) sample
- Fixed issue with Sensitivity Analysis utility (Classic UI) (#684)
- Fixed issue with Optimization utility (Classic UI) (#688)
- Fixed enthalpy and entropy calculation for Seawater Property Package (#682)
- Fixed Pipe Segment external diameter calculation
- Fixed issue with loading reaction sets for internal flowsheets in Flowsheet UO
- Fixed issue with CAPE-OPEN Property Package equilibrium calculations
- Missing compound parameter warnings are now optional

Version 8.8.2

- Optimized memory consumption and CPU usage
- Added mass balance residual and total energy balance to flowsheet results
- Added phase volumetric fractions
- Set default System of Units  (Classic UI) 
- Fixed issues with Sensitivity Analysis (Classic UI)
- Fixed ironpython script debugging
- Fixed/disabled display of dynamic properties in steady state
- Tentative fix for Excel.exe not closing in Spreadsheet UO after calculation
- Fixed memory leaks
- Fixed issue with Heat Exchanger UO
- Other fixes and enhancements

Version 8.8.1

- Control Panel for Controller Logical Block in Cross-Platform UI (CPUI)
- Added an option to use legacy convergence mode for Recycle blocks (#667)
- Improved CPUI initialization and loading times
- Fixed Dynamics Integrator not working in CPUI
- Fixed Reaktoro Property Package
- Fixed issue with reactor models
- Fixed Heat of Combustion plugin
- Fixed solid density calculation
- Fixed issue #669 (single compound partial sublimation when Tfus > Tsat)
- Fixed issue with rigorous column
- Fixed issue #656 (Crashing when using Simulation setup wizard)
- Fixed issue #657 (Faulty unit for Cp in compound creator wizard)
- Fixed issue #664: memory leak in automation mode
- Fixed issue with property package missing BIPs after calculating a binary envelope (Classic UI)

Version 8.8.0

- New search functionality to Property Table editors (Classic UI)
- New Object List Panel (classic ui)
- New Step feature in Dynamic Mode (Classic UI)
- New Recycle Smoothing Factor to improve convergence
- Implemented item ordering for Flowsheet Property Tables
- New Load Compound JSON files on startup (Classic UI)
- Implemented #630: User selected solver for PFR reactor (DotNumerics)
- Implemented #631: Compound Properties: Add 'Export to JSON' button
- Improved Azeotropic temperature calculation
- Workaround for invalid SSL Certificate at cheric.org
- Fixed Surface Tension calculation
- Fixed issue with Compound Creator Wizard
- Fixed issues with Data regression tool
- Added tabular t-dep data to compound constant properties
- Fixed issue with PFD designer
- Fixed issue #628: Native save dialog for Compound creator
- Fixed issue #649: Water electrolyzer results not updating
- Fixed issue #652: Compound separator generates mass
- Fixed issue #628: Utilities running
- Fixed issue #627: Delete or update user compound

Version 8.7.1

- Enhanced integration with DWSIM Pro
- Fixed issue with Spreadsheet UO
- Fixed/Enhanced Pump Curves subsystem
- Nested Loops Flash fixes
- Fixed Compressor energy stream creator in editor
- Fixed saving DWSIM files with embedded Flowsheet Unit Ops (#617)
- Fixed flowsheet view reduced after deactivating contol panel mode (#607)
- Fixed Extra property values not showing in hover tooltips in DWSIM versions > 8.2.1 (#610)

Version 8.7.0

- Import/Export NRTL/UNIQUAC/Wilson BIPs
- Import/Export PR/SRK/PRSV2/LKP BIPs
- Wilson BIP estimation
- Various Rigorous Column enhancements: new initial estimates selector, enhanced reporting, test convergence tool
- Data Regression Utility: added support for Wilson BIPs
- Data Regression Utility: Export regressed BIPs
- Export imported compounds to JSON (Classic UI)
- Estimate PID Controller parameters (Classic UI)
- Enhanced floating table drawing for big property lists
- Dynamic valve flow calculation now obeys Material Stream's maximum allowable dynamic flow rate
- Toggle show/hide object label
- Fixed Heat Exchanger sizing sample
- Fixed issue with CSTR
- Fixed issue with PRLK enthalpy/entropy calculations (#593)
- Fixed Reporting tool (Classic UI)
- Fixed infinite loop message issue
- Fixed axes in embedded dynamic mode charts
- Fixed phase split heuristics
- Fixed object recalculation not updating editor
- Fixed issue with SimpleLLE flash algorithm
- Fixed issue with single comp PH flash
- Fixed issue with Dynamics Cause and Matrix editor (Classic UI)
- Fixed port/connector positions for ChemSep column
- CAPE-OPEN Property Package Manager fix
- Added compound mass balance check for rigorous columns (#599)
- Fixed Shortcut Column calculation with subcooled and superheated feeds

Version 8.6.8

- Implemented compressor/expander pressure ratio calculation mode (#550)
- Update material stream when changing specs in dynamic mode (#588)
- Fixed issue #566 (Material Streams not updating - Classic UI)
- Fixed issue #567 ("What's New in DWSIM" dialog hides "Update Available" dialog)
- Fixed issues with defining number of stages and initial estimates for rigorous column (#590)
- Fixed issue with dynamic charts
- Fixed issue with compressor and expander performance curves
- Fixed memory leaks in dynamic mode
- Fixed issue with PID Controller
- Fixed issue with ChemSep column

Version 8.6.7

- Fixed issues with CoolProp Incompressible Mixtures (#563)
- Fixed issues with Steam Tables and CoolProp Property Packages
- Fixed an issue with Simultaneous Adjust Solver
- Fixed issues with online compound importing
- Fixed some UI issues
- Removed Online UNIFAC/MODFAC Structure retrieval tool (currently unavailable)

Version 8.6.6

- Added Mach number calculation and reporting for gas flow in pipes
- Added slurry viscosity correction for PFR and Pipe Segment (Yoshida et al, https://www.aidic.it/cet/13/32/349.pdf)
- New Modified Bubble-Point solver for Rigorous Columns
- Kinetic/HetCat/Conversion reactions/reactors now support compounds in solid phase
- Surface Tension is now calculated for all liquid phases
- General fixes to Rigorous Column model and solvers
- Fixed issue with Coolprop Incompressibles PP
- Fixed issues with Pump model
- Fixed Solid Cp calculation
- Other minor fixes and enhancements

Version 8.6.5

- Includes ThermoC Property Package  
- Dynamic Event transitions
- Export PFR Profile to new spreadsheet (Classic UI/CPUI)
- Heat Exchange Profile now available for all Heat Exchanger calculation modes
- Enhanced Heat Exchange Profile Viewer (CPUI)
- New Enthalpy calculation method (Liquid Cp + Excess)
- EOS-based models can now select Experimental Liquid Cp as Enthalpy calculation method
- Changed duration controls for Dynamics Integrator to allow periods higher than 24 hours (Classic UI)
- Fixed issues with Pure Compound Viewer (Classic UI)
- Fixed conversion reactor energy balance (#541)
- Fixed not being able to update kappa parameters for PRSV2 PP
- Fixed Heat Exchanger calculation when specifiyng invalid outlet temperatures
- Fixed Enthalpy calculation from Liquid Cp
- Fixed/added CO2 Normal Boiling Point
- Fixed Excess Enthalpy calculation
- Fixed Pump curves are not being correctly saved (#548)
- Fixed input issue with Pipe Hydraulic Profile on Classic UI (#543)
- German translation fix

Version 8.6.1

- Updated connections for Fuel Cell and Electrolyzer models
- Updated H/S/Cp calculation routine for Raoult's Law Property Package
- Added more Dynamics Integrator events to Script Manager
- Exposing Indicators' monitored values
- Fixed issue with Compound Viewer (Classic UI)
- Fixed some Inspector issues
- Other minor fixes and enhancements

Version 8.6.0

- Redesigned Undo/Redo feature (Classic & Cross-Platform UI)
- Better handling of unknown errors
- New standard volumetric flow units
- Fixed Input and PID controller editors (Classic UI)
- Fixed object deletion in context menu (Classic UI)
- Added fields to setup the equilibrium constant calculation in equilibrium reactions (Cross-Platform UI)
- Fixed Component Properties View: Liquid Phase Missing Property Displays (#521)
- Fixed Chemsep flowsheet mouse hover issue (#520)
- CoolProp fix density for INCOM mixture (#519)
- Bug fixes

Version 8.5.1

- Added messages log feature (Classic UI)
- Added Experimental liquid cp option for PRSV2
- Copy object ID to clipboard (Classic UI)
- Redesigned input box (Classic UI)
- Implemented feature request #502 (Include Stream Description/Comments for HMB)
- Implemented #503 (Mixer in dynamic mode, equalize all option)
- Implemented feature request #500 (Define profile segment from tabular data input Length/Elevation)
- Added t/h and t/min to mass flow unit set (#513)
- Redesigned material stream list (Classic UI)
- Fixed spreadsheet formatting
- Fixed thermo importing
- Fixed floating table formatting for compound amounts
- Fixed energy mixer icon
- Throwing exception for calculated negative flows in compound separator (#496)
- Fixed issue with dynamics integrator (Classic UI)
- Fixed issue #497 (Need clone ForcePhase for ShallowCopy MaterialStream?)
- Fixed deltaT conversion in phase envelope (Classic UI) (#492)
- Floating table adjustments
- Fixed diamter/height units for rig columns
- Fixed viscosity conversion
- Fixed calculation order for single object solver requests
- Fixed updating pump outlet pressure
- Fixed T/P units in column properties report
- Fixed issue #505 (Fix add json-compound)
- Fixed issue #494 ([Linux Cross-Platform UI] Reaction edit exception)
- Fixed issue #491 ([Linux Cross-Platform UI] New reaction buttons placement)
- Fixed issue #480 ([Linux Cross-Platform UI] Mono process use 100% CPU after solver failed to calculate)
- Fixed PR/SRK BIP not updating (#507)
- Other minor fixes and enhancements

Version 8.5.0

- New Object Palette (Classic UI)
- Added Aqueous Electorlytes (Reaktoro) Property Package
- Added Cut/Copy/Paste items to context menus (Classic UI)
- Removed dependency of the additional Python environments package
- Fixed an issue with Gibbs Reactor
- Removed interactive python console (Classic UI)
- Fixed compound search (Classic UI) (#489)
- Fixed Infinity Loop on Calc Critical Point in PR78 (#487)
- Other fixes and enhancements

Version 8.4.7

- Added Feed Recovery as specification for Distillation Columns
- Added context menu in compound selection panel for viewing, exporting and replacing (Classic UI)
- Exposed Tray Spacing for user definition in Rigorous Column
- Implemented Stop button for Cross-Platform UI (feature request #481)
- Fixed loading of additional compounds for Property Packages in CAPE-OPEN/Excel mode
- Improved initialization time
- Other bug fixes

Version 8.4.6

- Fixed memory leaks in Classic UI
- Overall performance and memory consumption improvements

Version 8.4.5

- New Henry's Constants database from https://henrys-law.org/
- Added MaterialStream.SetOverallMolarComposition() function
- Clear log when converging recycles (Classic UI)
- Fixed issue with kinetic and hetcat reaction editors (Classic UI)
- Removed OpenGL renderer (Classic UI)
- Fixed Classic UI freezing during calculations
- Fixed Compressor/Expander curve extrapolation
- Other minor fixes and enhancements

Version 8.4.4

- Implemented Natural Layout feature for PFD
- Display phase total amount in Material Stream editor (Classic UI)
- Implemented #461: warning messages when detecting unexpected phases for Pump, Compressor and Expander
- Fixed and updated Excel Add-In sample
- Fixed issue with macOS/Linux freezing when estimating missing NRTL/UNIQUAC parameters
- Fixed SVLLE flash algorithm error with forced solids
- Fixed #457: SetOverallMassComposition not working
- Fixed SetPropertyVal for Cape-Open UO
- Fixed deadlock on UIThread
- Fixed PFR pressure drop calculation
- Fixed issue with Liquid-Liquid Extraction column
- Fixed missing BIP message for UNIFAC models
- Fixed some property display units for heat exchanger
- Other minor bug fixes and UI adjustments

Version 8.4.3

- Updates to Simulate 365 Login and File Picker
- Nested Loops Flash optimizations
- Exposing Valve's Actual Kv
- Added "Invert Selection" to Edit menu (Classic UI)
- Zoom+Center on mouse double-click
- Fixed object cloning
- Fixed an issue with Air Cooler model (#421)
- Flowsheet zooming/centering fixes
- Fixed issue with Liquid Cp calculation
- Fixed a bug with Valve's Kv/Cv calculation mode
- Other minor fixes

Version 8.4.2

- Updated Cheméo parser to get data from new API endpoint
- Smart Object Solver disabled by default
- Added button to view all log messages
- Japanese translation review
- Fixed Dashboard window size for high-dpi displays
- Fixed System.ValueTuple version mismatch
- Fixed bug with OpenGL renderer (Classic UI)
- Fixed Excel Add-In not working
- Fixed PFR pressure drop calculation when Ntubes > 1 (discussion #445)
- Fixed bug #422: Error in CoolProp PH flash
- Fixed bug #444: Incorrect refrigerant outlet temperature
- Fixed bug #446: Large temperature drop across splitter

Version 8.4.1

- Steam Tables PP now checks for Water exclusivity on Material Streams
- Classic UI layout adjustments
- Fixed an issue with System.Tuple.dll

Version 8.4.0

- Smart Object Solving
- Fail-Safe Equilibrium Calculation method
- Force usage of Henry's constants
- Auto-estimate missing NRTL/UNIQUAC paremeters 
- New Property Package information window (Classic UI)
- Added Critical Point calculation routine for PR78
- More human-readable error messages
- PH Flash optimization
- PR/SRK enhancements
- Fixed issue with Pump's energy stream connection button in editor
- Added FOSSEE Custom Models to object selection palette (Classic UI)
- Fixed issue #425: IronPython - 'import csv' fails in Script Manager
- Fixed issue #429: Dynamic modelling for water heat exchanger does not work
- Fixed issue #432: Adding ExtraProperties to recycle or energy stream crashes flowsheet UI
- Fixed issue with Absorption Column
- Fixed data fetching from Cheméo
- Other minor fixes and enhancements

Version 8.3.5

- Phase Diagram now supports immiscible water (Classic UI)
- Display fractions as percentages in Material Stream editor (Classic UI)
- Updated CoolProp library version to 6.4.3
- Fixed some spreadsheet issues (Classic UI)
- Fixed an issue with Heater and Cooler UOs
- Fixed issue #418: Inert compound that reacts
- Fixed DWSIM requesting unnecessary permission to monitor keyboard input on macOS
- Fixed floating tables not working on macOS
- Fixed issue with saving initial estimates for Rigorous Column
- Fixed compound element parsing from formula
- Fixed water mass balance in immiscible flash
- Other minor bug fixes

Version 8.3.4

- Implemented Feature Request #395: Specification block not updated/solved
- Fixed bug #377: Simulation settings exception
- Fixed bug #407: Binary interaction parameters input not working
- Fixed bug #410: Incompressible fluid PH flash with any PR EOS does not work

Version 8.3.3

- Machine-generated translations for 14 languages (Classic UI)
- Estimation of Rigorous Column diameter and height
- Added SI Engineering units
- Fixed issue with Water Electrolyzer model
- Fixed issue with Compressor and Expander
- Fixed issue with Seawater Property Package
- Other minor fixes and enhancements

Version 8.3.2

- Several Electrolyzer Model enhancements: 
	- Supports Heavy Water + Deuterium
	- Supports User-defined Efficiency
	- Calculation of Thermoneutral and reversible voltages
	- Fixed calculation of outlet temperature/enthalpy
- Enhanced reliability of VLE PV Flash
- Enhanced reliability of Phase Envelope Utility
- Fixed Pump Head calculation
- Fixed Deuterium formation properties
- Other minor bug fixes

Version 8.3.1

- Improved reliability of VLE and VLLE flash algorithms
- Improved calculation speed for Gibbs Reactor model
- Fixed Gibbs Element Matrix editor (CPUI) (#371)
- Automation Interface fixes

Version 8.3.0

- Python Script Controller (Dynamics)
- Implemented Valve Opening/Kv[Cv] relationship types
- Implemented Valve Actuator Delay (Dynamics)
- New Distillation/Absorption Column convergence and property reports
- New PFR Non-Adiabatic Non-Isothermal mode (#167)
- PFR: User-defined linear pressure drop (#168)
- Expose Pump Head as a property 
- Implemented user-defined data table for calculation of Overall HTC in Pipe Segment (#238)
- Persist custom calculation order (#59)
- Changed kij editing table to matrix format (#49)
- Changed recycle mass flow error calculation
- Fixed D2O ideal gas enthalpy/gibbs energy of formation
- Fixed many High-DPI issues (Classic UI)
- Other bug fixes

Version 8.2.1

- Fixed Material Stream issues on Cross-Platform UI
- Fixed Python.NET interpreter on macOS/Linux (set Python library path on General Settings panel)
- Fixed CAPE-OPEN UO selection panel layout (Classic UI)
- Minor fixes

Version 8.2.0

- Updated ChemSep database to v8.32 - new compounds are available
- New Bulk Add Petroleum Fractions Tool (Classic UI)
- Property Package recommendations (beta feature - Classic UI)
- New Flowsheet Theme: Color Icons
- Adjustments to default Flowsheet Theme
- Fixed issue with XML Database loading
- Fixed an issue with Bubble Point Column Solver
- Fixed user-defined Unit Set not being added to list (Classic UI)
- Fixed issues with Heat Exchanger
- Other minor fixes

Version 8.1.1

- Fixed crashes when using certain Property Packages
- Fixed some editors not appearing correctly in High-DPI displays
- Fixed an issue with Air Cooler 2
- Fixed Classic UI not saving simulations on Linux
- Weather Panel is now hidden by default 
- Minor fixes

Version 8.1.0

- Fixed Classic UI crashing on Linux (any)
- Fixed Cross-Platform UI crashing on Ubuntu 18 and newer
- Fixed issues with Gibbs Reactor
- Fixed issues with CoolProp Property Package
- Fixed #359: Latent heat not fully transferred in heat exchanger
- Fixed #362: Mixer not respecting 1st law
- Classic UI layout fixes (Windows)
- Set Flash Calculation type on Simulation Wizard (Classic UI, Windows)
- Fixed PDF/SVG export on High-DPI displays (Cross-Platform UI)
- Fixed issues with Wilson Property Package
- Fixed issues with importing data from online sources (Classic UI)
- Sort material and energy streams list on editors (#358)
- Fixed an issue with Python initialization
- Rigorous Absorber solver improvements
- Fixed a bug with Bubble Point Rigorous Column solver

Version 8.0.4

- Toggle Weather Panel visibility (Classic UI)
- Fixed issues with Rigorous Column
- Fixed an issue with Automation3 interface
- Fixed issue #346 (PEM Fuel Cell)
- Phase Envelope fixes (Classic UI)
- Fixed PEM Fuel Cell editor
- Wind Turbine now uses rotor diameter instead of disk area
- Rolled back compound search behavior (#351)
- Fixed issue #352 (import compound)
- Fix for updating compound data from JSON (#354)
- Fixed pasting data in material stream composition table (#329)
- Fixed simplex penalty value for smoother minimization in conversion reactor (#356)
- Fixed Absorption Column stage naming

Version 8.0.3

- Fixed an issue with FOSSEE flowsheets loading
- Fixed an issue with PV Flash (#333)
- Fixed an issue with compound search on Classic UI (#328)
- Fixed an issue with Master Property Table (#337)
- Fixed an issue with single-compound flash and forced solids

Version 8.0.2

- Added Weather Conditions panel to Cross-Platform UI
- Fixed an issue with PFR
- Fixed an issue with single-compound flash and forced solids
- Disable/Enable automatic update checks

Version 8.0.1/8.0.0

- New Unit Operations:  PEM Fuel Cell, Water Electrolyzer, Wind Turbine, Hydroelectric Turbine,
  Solar Panel, Gibbs Reactor (Reaktoro), Air Cooler, Energy Stream Mixer
- New "Don't Calculate" Phase Equilibria Option
- Import Compounds from thermo/chemicals python packages
- New Quick Create Solid Compound tool
- New Flowsheet Weather component can provide ambient temperature, pressure, wind speed, 
  humidity and solar insulation data for Unit Operations
- Allow user to override flowsheet icons for Component/Compound and Solids Separator
- Pipe Segment UO can now use Flowsheet-provided weather information
- Bug fixes

Version 7.5.7

- Fixed a bug in PFR
- Fixed a bug in Rigorous Column
- Fixed an issue with LLE Diagram

Version 7.5.6

- Implemented #274: Number of Tubes in Tubular Reactors for Correct Pressure Drop Calculation
- Alternate calculation method for Gibbs Reactor
- Fixed #318: Error opening old file in 7.5.5
- Fixed #319: Error loading Compound Creator study
- Fixed #322: Suspicious branch in Valve.vb
- Throw errors (if any) when loading simulations in automation mode
- Fixed issue with Rigorous Column editor
- Fixed ideal gas Cp estimation
- Python Automation fixes

Version 7.5.5

- Dynamic models for Conversion, Equilibrium and Gibbs Reactors (beta)
- New API to run flowsheets in Dynamic Mode
- New calculation routine for Adiabatic Mode in Gibbs Reactor
- Added an option to choose the flow coefficient type in valves (Kv or Cv)
- PFD drawing optimizations
- Phase equilibria calculation enhancements
- Fixed issue with file saving
- Fixed issue with Distillation Column
- Fixed issues with Inspector Reports

Version 7.5.1

- Export Flowsheet drawing to PDF/SVG
- Redesigned search compound experience in Classic UI
- Fixed an issue with liquid phase stability test
- Fixed an issue with the Adjust Control Panel (Classic UI)
- Fixed Dynamic Separator sample
- Fixed crash when trying to load initial estimates for column when there's none (CPUI)
- Updated CPUI editors for Spreadsheet/Flowsheet UO
- Fixed Excel File loading in Files Manager

Version 7.5.0

- Energy Streams are now optional
- New Mass and Energy Balance Summary tool (Classic UI)
- Better Simulate 365 Dashboard integration
- Use Embedded Files in Flowsheet and Spreadsheet Unit Operations (Classic UI)
- Workaround for PH Flash temperature interpolation
- Enhanced Nested Loops VLE/VLLE Flash reliability
- Fixed issue with CoolProp Incompressible Mixtures PP
- Other fixes and enhancements

Version 7.4.0

- Auto-Connect Added Objects
- Fixed issue with Gibbs Reactor
- Fixed Conversion Reactor heat balance
- Fixed issue with temperature calculation in PH Flash
- Other fixes and enhancements

Version 7.3.3

- Fixed issue with Distillation Curves characterization (Cross-Platform UI)
- Set Rigorous Distillation Column pressure profile with top pressure and overall pressure drop
- Fixed issue with setting of compound flows in material streams
- Updated flowsheet object numbering
- Fixed Heat Exchanger calc outlet temperature mode
- Fixed Pipe Segment not being added in Cross-Platform UI

Version 7.3.2

- Fixed Conversion Reactor mass balance
- Reverted regression with overriding object color
- Fixed displaying of some Heat Exchanger properties
- CoolProp Incompressible Mixtures - throw error when Psat = 0
- Fixed object description in floating tables

Version 7.3.1

- Fixed a regression with displaying of error messages (issue 281)
- Fixed a regression with saving of simulations with PR78 Property Package

Version 7.3.0

- New Button Flowsheet Object (Classic UI)
- Disable/Enable Inline Display of Stream Properties
- Fixed Rigorous Column drawing
- Fixed CPUI's Welcome Screen in Dark Mode
- Display filename and line number in error messages
- Fixed PR78 Property Package
- Fixed issue #272: Input changes not passed to Subflowsheet
- Fixed issue #273: Change in temperature not a property in cooler

Version 7.2.0

- HTML Text Flowsheet Object (Classic UI)
- Display Energy Stream values in Flowsheet
- Display variables in plain/html text blocks in the flowsheet
- Fixed issue #265 - subflowsheet initialization
- Fixed kinetic/hetcat reaction conversion factors
- Fixed Python issue on Linux
- Added support for Python 3.10 (#246)
- Fixed issue with Conversion Reactor
- Fixed issue with automation and loading of System.Buffers
- Fixed issue with diffusion coefficients
- Fixed issue #263 - PR interaction parameters
- Fixed issues with Dynamic mode
- Fixed issues with CoolProp Property Packages
- Fixed XML serialization issue
- Fixed issue with UNIQUAC model
- Fixed issue with Single Compound Flash
- Other fixes and enhancements

Version 7.1.2

- Simultaneous Correction solver for Absorption/Extraction Column
- Set Flowsheet Fonts for each Style
- Fixed issue with GERG-2008 Property Package
- Fixed an issue with Conversion Reactor
- Fixed an error in density/compressibility calculation (EOS)
- Fixed custom ordering of Master Property Table objects

Version 7.1.1

- Fixed initialization issue
- Flat color theme by default

Version 7.1.0

- Using mixing rule for rackett liquid density (#232)
- Implemented COSTALD method for liquid density calculations (#231)
- Implemented Total Condenser subcooling in Rigorous Column model
- Fixed Newton-Raphson Rigorous Column solver
- Define global stage efficiency in Rigorous Column model
- Black-and-white flowsheet color theme
- New splash screen
- Globally set size of flowsheet object labels
- Splitter editor fixes (#233)

Version 7.0.1

Author              Description
Daniel Wagner     Fixed bugs in rigorous column editor
Daniel Wagner     Fixed issue 229: Bug in conversion reactor
Daniel Wagner     Worksheets now have 65536 rows
Daniel Wagner     Fixed issue 234: Adjuster error between target and manipulated value
Daniel Wagner     Fixed issue 234: zero-flow errors in some unit operations
Daniel Wagner     Fixed issue 230: bug in compound viewer
Daniel Wagner     Other minor fixes and enhancements

Version 7.0.0

Author              Description
CGC GmbH            Integration with Simulate 365 account + File Picker (Classic UI)
Gregor Reichert     Output Energy Stream - Conversion Reactor 
Daniel Wagner     Added CPUI editor for Property Package Equilibrium settings
Daniel Wagner     Added CPUI Editor for Gibbs Reactor's Element Matrix
Daniel Wagner     Fixed negative experimental thermal conductivity in some compounds
Daniel Wagner     Fixed issue with LK reduced volume calculation
Daniel Wagner     Fixed issue with PR78 model
Gregor Reichert     Fixed Sensitivity Analysis
Daniel Wagner     Fixed a NL PH Flash issue
Daniel Wagner     Fixed Flowsheet Optimizer layout (Classic UI)
Daniel Wagner     Fixed an issue with cubic equation root finding
Daniel Wagner     Other minor fixes and enhancements

Version 6.7.1

Author              Description
Daniel Wagner     Exposing Activity/Fugacity/Diffusion coefficients from compounds in Material Streams
Daniel Wagner     Added Ideal Gas Heat Capacity as a Phase property
Daniel Wagner     Fixed issue 213: Mac OS - Binary Envelope failed
Daniel Wagner     Fixed issue 214: Mac OS - Objects Alignment button get crash
Daniel Wagner     Fixed issue 216: Carbon Combustion sample cannot be calculated
Daniel Wagner     Fixed issue with saturation condition calculations
Daniel Wagner     Fixed duplicate name when adding objects to the flowsheet

Version 6.7.0

Author              Description
Daniel Wagner     IronPython Interactive Console (Classic UI)
Daniel Wagner     Live View for Dynamic Integrator (Classic UI)
Daniel Wagner     Fixed issues with Nested Loops Flash
Daniel Wagner     Fixed Equilibrium Reactor model
Daniel Wagner     Fixed issues with Pipe Hydraulic Profile editor (Classic UI)
Daniel Wagner     Fixed Classic UI HiDPI layout
Daniel Wagner     Fixed issue 207: Mix liquid and liquid1 properties different even for single liquid
Daniel Wagner     Fixed issue 199: Minor issue with Splitter object

Version 6.6.3

Author              Description
Daniel Wagner     Fixed Equilibrium Reactor Adiabatic calculation mode
Daniel Wagner     Fixed some Classic UI issues
Daniel Wagner     Fixed issues with Pipe Segment editor (Classic UI)
Daniel Wagner     Fixed an issue with Material Stream flow specification (#198)
Daniel Wagner     Fixed issues with Petroleum Characterization utilities
Daniel Wagner     Fixed Splitter balance check

Version 6.6.2

Author              Description
Daniel Wagner     DWSIM now uses the System Font in Classic UI
Daniel Wagner     Enhanced stability of Equilibrium Reactor calculation in Adiabatic mode
Daniel Wagner     Fixed a regression in Pipe Segment UO
Daniel Wagner     Fixed Classic UI layout in High-DPI displays
Daniel Wagner     Input Boxes can now be used in Steady-State mode

Version 6.6.1

Author              Description
Daniel Wagner     Updated User's guide
Daniel Wagner     Updated tooltips for Script Editor in Classic UI
Daniel Wagner     Fixed issues with File Provider
Daniel Wagner     Fixed issues with CoolProp Property Package
Daniel Wagner     Improved Pipe Segment UO calculation stability
Daniel Wagner     Steady-State Controller Control Panel is now dockable (Classic UI)
Daniel Wagner     Added energy stream calculation mode to cooler
Daniel Wagner     Added Diameter as an editable property for PFR
Daniel Wagner     Added Flowsheet.ClearLog() function
Daniel Wagner     Implemented Temperature Approach for Equilibrium reactions
Gregor Reichert     Fixed an issue with SVE calculation
Gregor Reichert     Fixed an issue with Solids Separator UO
Daniel Wagner     Other minor fixes and enhancements

Fixed issues from GitHub issue tracker (https://github.com/DanWBR/dwsim6/issues/):

Daniel Wagner     [Enhancement] Format Number in the Reaction Interface Support Engineering Notation #185
Daniel Wagner     [Bug] Script Manager: Click on API Help Button Opens Explorer with Page Not found #178
Daniel Wagner     [Bug] Copy Data to Clipboard in Material Streams Interface #176
Daniel Wagner     [Bug] Kinetic with Python Script the DO RO Shall be Hidden #175
Daniel Wagner     [Bug] Clicking on Open Python Script Editor Several Times Create Several Script Windows #174
Daniel Wagner     [Bug] A Product as a Base Component #172
Daniel Wagner     [Enhancement] Use Rate instead of Velocity in Reaction Interface #171
Daniel Wagner     [Bug] Basis Component in Reaction Interface #170
Daniel Wagner     [Bug] DWSIM Calculate conversions for Products #169

Version 6.6.0

Author              Description
Daniel Wagner     New 'Files' feature enables adding external files to the flowsheet
Daniel Wagner     Updated User Guide
Daniel Wagner     Added Inspector Report for Gibbs/Equilibrium Reactors
Daniel Wagner     Fixed Python Script Import/Export (Classic UI)
Daniel Wagner     Fixed async script execution

Version 6.5.6

Author              Description
Daniel Wagner     Fixed an issue with Compressor/Expander calculation
Daniel Wagner     Fixed an issue with Steam Tables Property Package
Daniel Wagner     Fixed an issue with the Pipe Segment properties editor (Cross-Platform UI)

Version 6.5.5

Author              Description
Daniel Wagner     Python.NET Runtime now works with any Python 3.x distro
Daniel Wagner     Fixed issues with Rigorous Column solvers
Daniel Wagner     Pipe Segment UO's Hydraulic Profile editor now allows pasting from clipboard (Classic UI)
Daniel Wagner     Fixed error on duplicate external components
Daniel Wagner     Fixed an issue with Conversion Reactor UO
Daniel Wagner     Custom Actions for Flowsheet Object's Double Click event
Daniel Wagner     Other minor fixes and enhancements

Version 6.5.4

Author              Description
Daniel Wagner     New Steam Tables (v2) Property Package supporting regions 4 and 5
Daniel/Gregor       Rewritten Flash Algorithm for single compounds
Daniel Wagner     New Interface for External Solvers
Daniel Wagner     Import/Export Scripts in Script Manager (Classic UI)
Daniel Wagner     Python.NET defaults to Python 3.9 on Windows OS
Daniel Wagner     Fixed an issue with the Python Script runner
Daniel Wagner     Fixed an issue with the Compound Creator
Daniel Wagner     Fixed an issue with text-to-number conversion in some regions
Daniel Wagner     Fixed Heat Exchanger Shell-and-Tube editor fouling units
Daniel Wagner     Fixed issues with UNIQUAC model and UNIQUAC/NRTL parameter estimation
Daniel Wagner     Fixed NRTL/UNIQUAC parameter estimation in Data Regression utility
Daniel Wagner     Do not display dynamic properties in steady-state mode
Daniel Wagner     Added Pressure Drops to listed Heat Exchanger properties
Daniel Wagner     Fixed an issue with Pipe Segment's property retrieval
Daniel Wagner     Fixed issue #155: Pressure-Enthalpy Flash with CAPE-OPEN Property Package fail for some Operation Units
Anders Andreasen    Fixed issue #156: Bug in calculation of internal energy and Helmholtz energy
Daniel Wagner     Fixed issue #157: Multivariable Optimization and Sensitivity Analysis cannot use Spreadsheet variables

Version 6.5.3

Author              Description
Daniel Wagner     Fixed crashes when opening the General Settings window (Classic UI)
Daniel Wagner     Added a Numerical Method setting to Equilibrium Calculations
Daniel Wagner     Python Script UO CAPE-OPEN Wrapper now supports Python.NET
Daniel Wagner     Fixed issues with Compound Creator (Classic UI)
Daniel Wagner     Other minor fixes and enhancements

Version 6.5.2

Author              Description
Daniel Wagner     Fixed issues with Python.NET Interpreter, which now defaults to Python 3.8
Daniel Wagner     Fixed issues with Excel Unit Operation
Daniel Wagner     Other bug fixes

Version 6.5.1

Author              Description
Daniel Wagner     New Feature: Add Chart Objects from Charts collection to the Flowsheet
Daniel Wagner     New Feature: Export compound data to Excel file
Daniel Wagner     Updated IronPython+Libs to v2.7.11
Daniel Wagner     Fixed issue 146: Dynamics Manager remove button not working (Cross-Platform UI)
Daniel Wagner     Fixed issue 147: Inspector could not be started (Linux)
Daniel Wagner     Fixed issue 151: Wrong units for formation terms of electrolytes
Daniel Wagner     Fixed issue 152: Error on viewing sub flowsheet
Daniel Wagner     Added an option to define solids handling in the Simulation Wizard (Classic UI)
Daniel Wagner     Fixed issue with Rigorous Column
Daniel Wagner     Fixed solver freezing in certain situations
Daniel Wagner     Fixed a bug with the SRK Adv Property Package

Version 6.5.0

Author              Description
Daniel Wagner     Feature Request 134: Force Material Stream Phase (Vapor, Liquid or Solid)
Daniel Wagner     Feature Request 57: Edit properties of generated petroleum fractions (Classic UI)
Daniel Wagner     Feature Request 63: Display only streams allowable to connect in connections panel (Cross-Platform UI)
Daniel Wagner     Feature Request 65: Insert standard pipe sizes in Pipe Hydraulic Profile editor
Daniel Wagner     Fixed Classic UI unresponsiveness
Daniel Wagner     Fixed issues with Compound Creator (Classic UI)
Daniel Wagner     Fixed loading of external PPs/UOs
Anders Andreasen    Fixed single compound issue with Bulk C7+ characterization utility (Classic UI)
Daniel Wagner     Other bug fixes and enhancements

Version 6.4.9

Author              Description
Daniel Wagner     Implemented feature request #126: Dynamics Integrator pause and resume (Classic UI)
Daniel Wagner     New Separator Filler Utility (Dynamics)
Daniel Wagner     Fixed issue #138: Flowsheet can't be saved
Daniel Wagner     Fixed issue #137: Estimate Pipe Overall Heat Transfer Coefficient
Daniel Wagner     Fixed issue #130: Stream Enthalpy not being correctly set by CAPE-OPEN Property Packages
Daniel Wagner     Fixed issues with Seawater Property Package 
Daniel Wagner     Fixed drawing of some PFD Objects
Daniel Wagner     Fixed Switch logical block behavior
Daniel Wagner     Fixed active/inactive buttons not updating status in object editors (Classic UI)
Daniel Wagner     Fixed Integrator results sheet formatting
Daniel Wagner     Dynamics Volume-Temperature (VT) Flash fixes
Daniel Wagner     Fixed distance units handling (Classic UI)
Daniel Wagner     Fixed Liquid-Liquid Extraction column not working

Version 6.4.8

Author              Description
Daniel Wagner     Updated User's Guide
Daniel Wagner     Added Model Customization samples
Daniel Wagner     Enhanced reliability of the Rigorous Column model solvers
Daniel Wagner     Fixed issue 129 - CAPE-OPEN Thermodynamic Package configure failed
Daniel Wagner     Fixed External Temperature gradient calculation in Pipe Segment model
Daniel Wagner     Added visualization of External Temperature to Pipe Segment model
Daniel Wagner     Fixed infinite loop in Electrolyte Property Packages
Daniel Wagner     Fixed Adjust/Set not being inactive when they should
Daniel Wagner     Fixed a bug with NL VLLE flash algorithm
Daniel Wagner     Other minor fixes and enhancements

Version 6.4.7

Author              Description
Daniel Wagner     New Database with Food Compounds (https://github.com/Spogis/DWSIMFoodProp)
Daniel Wagner     Updated CoolProp libraries to v6.4.1
Daniel Wagner     Grouped all Property Package editors in a single window (Classic UI)
Daniel Wagner     Exposed CSTR's Vapor Residence Time and Headspace
Daniel Wagner     Added an option to import compound data into Compound Creator from JSON files
Daniel Wagner     Fixed issues with some flash algorithms
Daniel Wagner     Fixed issues with Compound Creator
Daniel Wagner     Fixed Gibbs/Equilibrium/Conversion Reactor mixed-phase product enthalpies
Daniel Wagner     Fixed a bug with solids handling
Daniel Wagner     Fixed a bug in Seawater Property Package 
Daniel Wagner     General UI Fixes

Version 6.4.6

Author              Description
Daniel Wagner     Added Wilson Activity Coefficient Property Package
Daniel Wagner     Updated/Redesigned Compound Creator (Classic UI)
Daniel Wagner     Added Compound Creator Wizard to Welcome Screen (Classic UI)
Daniel Wagner     Smoother compound search (Classic UI)
Daniel Wagner     Updated Automation interface
Daniel Wagner     Added PID Controller Setpoint property
Daniel Wagner     Added Dynamic Integrator scripting events
Daniel Wagner     Decreased Auto-Layout distance between objects

Version 6.4.5

Author              Description
Daniel Wagner     Fixed Compressor/Expander power calculation in Polytropic mode
Daniel Wagner     Fixed Gibbs Reactor in Adiabatic mode
Daniel Wagner     Fixed issue with VLLE Flash
Daniel Wagner     Steady-State Adjust/Controller enhancements
Daniel Wagner     Fixed UNIFAC-LL (issue 118)
Daniel Wagner     Fixed Condenser/Reboiler pressure editing (Cross-Platform UI)
Daniel Wagner     Fixed editors not updating after flowsheet solve (Cross-Platform UI)
Daniel Wagner     Fixed issue in Advanced Kinetics expression parser
Daniel Wagner     Fixed Solids Separator energy balance warning

Version 6.4.4

Author              Description
Daniel Wagner     Fixed issue 111 (The field is not updated correctly after the method converges)
Daniel Wagner     Fixed issue 117 (Issue with recycling mixed streams)
Daniel Wagner     Fixed issue with VLE PT Flash
Daniel Wagner     Added an option to use IO Flash in VLE/VLLE equilibrium calculations
Daniel Wagner     Fixed an issue with simultaneous adjust solver
Daniel Wagner     Fixed PFR volume iteration
Daniel Wagner     Fixed flowsheet update after finishing calculation
Daniel Wagner     Fixed units for some properties in Excel Add-In
Daniel Wagner     Fixed conversion from kW to MJ/h
Daniel Wagner     Fixed conversion of BTU/h and MMBTU/h
Daniel Wagner     Fixed issues with Heat Exchanger Shell and Tube calculation mode
Daniel Wagner     Darker green color in digital gauge

Version 6.4.3

Author              Description
Daniel Wagner     Improved stability and reliability of the Distillation/Absorption Column model     
Daniel/Gregor       Improved stability and reliability of equilibrium calculations
Daniel Wagner     Fixed Heat Exchanger Pinch Point calculation mode
Daniel Wagner     Fixed a bug in PFR particle diameter conversion
Anders Andreasen    Partial fix for Reid Vapor Pressure calculation
Alexander Semenyak  Fixed array access in PR78 Property Package
Alexander Semenyak  Fixed comma separator in non-dot decimal separator cultures
Jarl Pedersen       Fixed Globalization issue for parsing Pipes.dat file
Jarl Pedersen       Fixed a bug with Flowsheet Optimization tool (CUI)
Daniel Wagner     Fixed CoolProp compound aliases     
Daniel Wagner     Fixed bugs in GERG2008 Property Package
Daniel Wagner     Refactored PRLK Property Package

Version 6.4.2

Author              Description
Daniel Wagner     Code optimization and calculation speed improvements     
Daniel Wagner     Fixed Heat Exchanger Pinch Point calculation mode
Daniel Wagner     Fixed a bug in Automation Library
Daniel Wagner     Fixed a regression in Property Package cloning
Daniel Wagner     Fixed a bug with Rigorous Column spec unit conversion
Daniel Wagner     Fixed a bug with PFR
Gregor Reichert     Fixed VLLE PS Flash

Version 6.4.1

Author              Description
Daniel Wagner     Fixed issues with Equilibrium and Gibbs Reactors
Daniel Wagner     Fixed issues with Expander, Compressor and Heat Exchanger Models
Daniel Wagner     Fixed memory leaks in Automation mode
Daniel Wagner     Fixed an issue with forced solids
Daniel Wagner     Fixed issues in some CAPE-OPEN interface functions
Daniel Wagner     Fixed Spreadsheet Unit Operation heat balance
Daniel Wagner     Reduced saved file loading time
Gregor Reichert     Fixed solids handling in some equilibrium calculations
John Konecny        Fixed/Refactored Chemeo data importing (issue #97)

Version 6.4.0

Author              Description
Daniel Wagner     Fixed stability and reliability issues with equilibrium calculations
Gregor Reichert     Fixed bugs in Simple LLE and Nested Loops VLLE Flashes
Daniel Wagner     Optimized Automation2 flowsheet loading time
Anders Andreasen    Implemented ANSI/IEC Valve sizing for Steady State with Masoneilan two-phase equation
Daniel Wagner     Fixed some bugs in Heat Exchanger and Pump Unit Ops
Anders Andreasen    Reworked Valve Unit Op to fully IEC 60534 compliant for turbulent flow both choked and no-choked conditions
Anders Andreasen    Updated Petukhov heat transfer coefficient correlation to a version with better capabilities in transition flow (ref. Cengel)
Daniel Wagner     Added outlet Vapor Fraction calculation mode to Heat Exchanger
Danie/Anders        Fixed a bug in Orifice Plate calculation
Alexander Semenyak  Fixed array access in PengRobinson78
Daniel Wagner     Fixed a bug with LLE diagram (Classic UI)
Anders Andreasen    Fixed a bug with Lockhart-Martinelli pressure drop correlation
Anders Andreasen    Bug fix unit conversion SI/Emeprial in Beggs and Brill two-phase friction factor
Anders Andreasen    Fixed a problem with equvalent length from fitting being interger instead of double
Anders Andreasen    Moving pipe fittings into temperature loop to allow pipe flow correlation to be used for dP calc
Anders Andreasen    Changed mix liquid mixing rules for viscosity and thermal conductivity
Anders Andreasen    Added emulsion model, and enabling different viscosity and thermal conductivity for different liquid phase equilibrium reaction basis units
Daniel Wagner     Fixed a bug in PFR model
Daniel Wagner     Fixed conversion of molar concentration PFR/CSTR
Anders Andreasen    Removed JT effect in Pipe Unit Op, and replaced with Emulsion check
Daniel Wagner     Added Reboiled/Refluxed Absorber modes for Rigorous Distillation Column Unit Op
Daniel Wagner     Fixed flowsheet solver stop request
Daniel Wagner     Display currently calculating objects in green color
Daniel Wagner     Fixed conversion from mm to m
Anders Andreasen    Small bug fix in Pc Lee-Kessler, added a Riazi method for Pc/Tc
Anders Andreasen    Changed C7+ Petroleum characterisation to handle a single component
Daniel Wagner     Fixed issue 89: stream report error
Daniel Wagner     Fixed issue 86: SLE-Flash phase composition not 100%
Daniel Wagner     Fixed issue 83: Binary Envelope - Flash algo not suitable for LLE
Daniel Wagner     Fixed issue 82: PVF and TVF flash - no second liquid phase
Daniel Wagner     Fixed issue 64: Rugosity and thermal conductivity not displayed for default materials
Daniel Wagner     Fixed issue 55: Redundant Kij for Water and CO2 
Daniel Wagner     Fixed issue 89: stream report error
Daniel Wagner     Other bug fixes and enhancements

Version 6.3 Update 7

- [CHG] Dynamic Integrator interval can now be set in milisseconds
- [FIX] Bug fixes

Version 6.3 Update 6

- [FIX] Bug fixes

Version 6.3 Update 5

- [CHG] Optimized script execution in advanced kinetic reactors
- [FIX] Fixed convergence issues with Liquid-Liquid Extractor
- [FIX] Fixed convergence issues with Gibbs Reactor
- [FIX] Fixed issues with equilibrium calculations
- [FIX] Layout and other fixes

Version 6.3 Update 4

- [NEW] Advanced Python Script Kinetics
- [CHG] PR/SRK calculation speed improvements
- [CHG] Rigorous Column solver improvements
- [FIX] Thermo subsystem fixes
- [FIX] Bug fixes

Version 6.3 Update 3

- [CHG] Enhanced Automation functionality
- [FIX] Fixed issues with phase equilibria calculation in some specific cases
- [FIX] Other fixes and enhancements

Version 6.3 Update 2

- [CHG] Rigorous Column solver reliability and speed enhancements
- [FIX] Bug fixes

Version 6.3 Update 1

- [NEW] Rigorous Column BP Solver now supports all Condenser/Reboiler specifications
- [FIX] Bug fixes and enhancements

Version 6.3

- [NEW] New Thermodynamics subsystem with Univeral Flash Algorithm used by default
- [FIX] Bug fixes and enhancements

Version 6.2 Update 4

- [NEW] Added an option to disable skipping of equilibrium calculation on some 
		Material Streams (feature introduced in Update 2)
- [CHG] Usage of IPOPT solver in Equilibrium Reactor is optional
- [FIX] Minor bug fixes

Version 6.2 Update 3

- [NEW] Added an editor for custom properties (Classic UI)
- [CHG] Updated Equilibrium Reactor Solver
- [FIX] General bug fixes and enhancements

Version 6.2 Update 2

- [CHG] Enhanced reliability of the Flash Algorithms
- [CHG] Optimized calculation speeds by removing unnecessary Material Stream calculations
- [FIX] General bug fixes and enhancements

Version 6.2 Update 1

- [NEW] Multiphase (SVLLE) Gibbs Minimization Flash Algorithm
- [NEW] Added more units for mass, standard condition volumetric and power/heat flow
- [NEW] Added a new plugin for Heat of Combustion calculation
- [FIX] Bug fixes

Version 6.2

- [NEW] New compounds: Sulfuric Acid, Solid Carbon, Mercury, Casein, Lactose, 
        Methyl Oleate, Myristic Acid, Triolein
- [NEW] GERG-2008 Property Package
- [NEW] PC-SAFT (with Association Support) Property Package
- [NEW] Peng-Robinson (1978) Property Package
- [NEW] Temperature-dependent Interaction Parameter PR78/SRK Property Packages
- [FIX] Fixed Dynamic Mode error messages
- [FIX] Fixed an issue with Gibbs Reactor's element matrix editor
- [FIX] Fixed flowsheet object appearance editor (Classic UI)
- [FIX] Minor bug fixes

Version 6.1 Update 10

- [CHG] Changed minimum required .NET Framework version to v4.6.2 on Windows
- [FIX] Fixed Unit Operations energy balance check
- [FIX] Fixed PFR energy balance
- [FIX] Fixed a regression in Nested Loops VLLE Flash
- [NEW] Added an option to open editors with a double-click (Classic UI)

Version 6.1 Update 8/9

- [FIX] Fixed a regression with Nested Loops VLE Flash Algorithm

Version 6.1 Update 7

- [CHG] Enhanced reliability of Gibbs Reactor solver
- [FIX] Fixed PR/SRK Interaction Parameters missing on first run
- [FIX] Fixed CSTR convergence in some cases
- [FIX] Fixed an issue with the Element Matrix editor on Gibbs Reactor
- [FIX] Fixed reaction editors windows being modal (Classic UI)
- [FIX] Other minor bug fixes

Version 6.1 Update 6

- [NEW] Added an option to initialize Gibbs Reactor solver from a previous valid solution
- [FIX] Mono/Linux bug fixes
- [FIX] Fixed Sensitivity Analysis window on Cross-Platform UI

Version 6.1 Update 5

- [NEW] Added Mean Ionic Activity Coefficient property
- [CHG] Updated valve P2 calculation in kv gas mode
- [CHG] Added valve equations for supercritical expansion
- [FIX] Fixed issues 4, 20, 21, 22, 23, 24, 25, 27, 29, 30 and 31 (https://github.com/DanWBR/dwsim6/issues?q=is%3Aissue+is%3Aclosed)
- [FIX] Rewritten Gibbs reactor solver
- [FIX] Bug fix CAPE-OPEN UO connection update
- [FIX] Fixed null property error when displaying on Property Table
- [FIX] Fixed handling of partial liquefaction
- [FIX] Other minor bug fixes

Version 6.1 Update 4

- [CHG] Updated Python.NET library on Windows to match Python 3.7 runtime
- [FIX] Fixed a bug with master property table
- [FIX] Fixed Excel Add-In
- [FIX] Fixed issues 15, 16, 17 and 19 (https://github.com/DanWBR/dwsim6/issues)

Version 6.1 Update 3

- [NEW] Added an option to force reset of all objects before running a Schedule (Dynamics)
- [NEW] Added an option to close all editors (Cross-Platform UI)
- [CHG] Updated Gibbs/Equilibrium Reactor solvers
- [FIX] Fixed PID Controller not associating with Linked scripts
- [FIX] Other bug fixes

Version 6.1 Update 2

- [NEW] Added Helper Functions to Flowsheet (Scripting)
- [CHG] Updated Spreadsheet property importing/exporting to include units
- [FIX] Bug fixes

Version 6.1 Update 1

- [CHG] Enhanced spreadsheet performance (Cross-Platform UI)
- [FIX] Fixed a bug with the calculation of henry's constant
- [FIX] Fixes for High-DPI displays (Classic UI)
- [FIX] Fixed an issue on saving simulations with Master Property Tables
- [FIX] Other bug fixes

Version 6.1

- [NEW] Added support for the new Neural Network Unit Operation
- [NEW] Flowsheet Auto-Layout function
- [FIX] Bug fixes and enhancements

Version 6.0 Update 7

- [FIX] Bug fixes and adjustments

Version 6.0 Update 6

- [FIX] Fixed a bug in Dynamic Mode
- [FIX] Other fixes and enhancements

Version 6.0 Update 5

- [NEW] Added new Automation interface (Automation2), works on Linux and macOS
- [FIX] Fixed Energy Stream editor (Classic UI)
- [FIX] Fixed a bug with Black Oil Property Package
- [FIX] Fixed Compound Creator's Liquid Cp regression (Classic UI)
- [FIX] Fixed PFD definition on macOS when using CPU Renderer
- [FIX] Other fixes and enhancements

Version 6.0 Update 4

- [FIX] Fixed default units for Cp, Cv and entropy (Excel Add-In)
- [FIX] Fixed Material Stream editor not showing the Dynamic Spec tab (CPUI)
- [FIX] Fixed/Updated some dynamic models

Version 6.0 Update 3

- [NEW] Dynamic Models for CSTR and PFR
- [NEW] Added Search Box to Cross-Platform UI PFD
- [FIX] Bug fixes and enhancements

Version 6.0 Update 2

- [NEW] Dynamic Model for Heat Exchanger
- [NEW] PID Controller Wind-Up Guard
- [NEW] Dynamic Integrator flowsheet charts for Monitored Variables
- [FIX] Bug fixes and enhancements

Version 6.0 Update 1

- [NEW] Added a Real-Time Step Duration property to Dynamic Integrator
- [FIX] Fixed PID Controller Manual Mode
- [FIX] Fixed Material Stream editor issues when in Dynamic Mode
- [FIX] Other fixes

Version 6.0

- [NEW] Dynamic Simulation Mode
- [NEW] New Object Types: PID Controller, Analog/Digital/Level Gauges, Input Box, Switch
- [NEW] New PID Controller Tuning tool
- [NEW] Store/Restore Flowsheet Solutions
- [FIX] Various bug fixes and enhancements

Version 5.8 Update 11

- [FIX] Fixed Compressor/Expander Head calculations
- [FIX] Fixed Compressor/Expander not being added to the flowsheet (Cross-Platform UI)
- [FIX] Fixed display of first and last stage pressures of Absorption Columns

Version 5.8 Update 10

- [NEW] Update compound data from JSON file while importing
- [FIX] Updated SVLLE Flash Algorithm to handle forced solids
- [FIX] Fixes for High DPI displaying (Classic UI)
- [FIX] Raoult's Law/Activity Coeff. Property Packages: added an option to calculate Solid Phase Enthalpy with Solid Cp
- [FIX] General bug fixes and minor enhancements

Version 5.8 Update 9

- [FIX] General bug fixes and minor enhancements

Version 5.8 Update 8

- [NEW] Added a Pervaporation sample
- [NEW] Added support for external Unit Operations
- [NEW] Added the ability to load and use images as flowsheet object icons for Python Script UOs
- [FIX] Fixed some automation bugs
- [FIX] Fixed Pipe insulation calculation
- [FIX] Bug fixes

Version 5.8 Update 7

- [NEW] Added Performance Curves and Polytropic Process support to Compressor and Expander
- [FIX] Fixed single compound phase detection
- [FIX] Other bug fixes

Version 5.8 Update 6

- [NEW] Define the number of grouping rows in Master Property Table
- [FIX] Fixed loading and saving of simulation files in mobile version format (Android/iOS)
- [FIX] Fixed Absorber Column in Liquid-Liquid Extraction mode
- [FIX] Fixed the Filter property editor in Cross-Platform UI
- [FIX] Fixed Filter cake resistance unit conversion
- [FIX] Fixed the Script Editor not working on Classic UI
- [FIX] Other bug fixes

Version 5.8 Update 5

- [NEW] Integrated Solution Inspector with object editors
- [CHG] Enhanced compound selection panel in simulation setup wizard (Classic UI)
- [FIX] Fixed a bug with Master Tables
- [FIX] Fixed Excel Add-In Settings panel not loading correctly
- [FIX] Other bug fixes

Version 5.8 Update 4

- [NEW] Added a Tag property to compounds for custom ordering
- [NEW] Added Compound ordering capability to Cross-Platform UI (CPUI)
- [NEW] Enhanced object connections editor (CPUI)
- [FIX] Fixed Spreadsheet Copy/Paste (CPUI)
- [FIX] Fixed Compressor/Expander calculation mode selection (CPUI)

Version 5.8 Update 3

- [FIX] Fixed Valve Kv calculation mode for Gas/Steam
- [FIX] Fixed loading of properties for some Unit Operations
- [FIX] Other minor bug fixes

Version 5.8 Update 2

- [NEW] Added a new VLLE Flash Algorithm tweak to check for alternative liquid phase compositions on initial VLE PT Flash
- [FIX] Fixed Rigorous Column automatic initialization
- [FIX] Fixed number of trial compositions not changing on Flash Algorithm editor

Version 5.8 Update 1

- [CHG] Changed target .NET Framework version to 4.6.1 on Windows
- [CHG] Reduced the size of the User Guide PDF file
- [FIX] Fixed Automation feature
- [FIX] Fixed some issues with ReoGrid formula parsing
- [FIX] Enhanced reliability of liquid phase instability detection

Version 5.8

- [NEW] Enhanced Spreadsheet Tool
- [NEW] 2D Charts Tool
- [NEW] Enhanced Script Editor (Cross-Platform UI)
- [NEW] Dynamic Script Snippets
- [CHG] Redesigned Cross-Platform UI
- [CHG] Redesigned Property Package editors
- [FIX] Fixed some unit conversions for reaction basis
- [FIX] Fixed text to number conversions
- [FIX] Fixed flowsheet dragging while zoomed
- [FIX] Fixed PFR heat balance
- [FIX] Fixed liquid phase viscosity calculation for supercritical compounds
- [FIX] Fixed Splitter ratios calculation mode
- [FIX] Workaround for math expression parsing errors

Version 5.7 Update 14

- [CHG] Added 'This' to python vars (Python Script UO)
- [FIX] Fixed flowsheet dragging while zoomed
- [FIX] Fixed exception when launching the Script Editor (Classic UI)
- [FIX] Fixed Energy Stream connection editors for Python Script UO (Classic UI)

Version 5.7 Update 13

- [NEW] Insert IronPython Script Snippets (Classic UI)
- [CHG] Restored Reference Object functionality to Controller/Adjust Logical Block
- [CHG] Restored Maximum Iterations editor to Recycle Logical Block
- [CHG] Optimized Isothermal Compressibility calculation
- [FIX] Fixed layout of object editors (Classic UI)
- [FIX] Fixed Thermo library registration
- [FIX] Fixed Molar Volume value in Material Stream report
- [FIX] Minor bug fixes

Version 5.7 Update 12

- [NEW] Added the ability to work with reaction parameters in optimization and sensitivity analysis tools (Classic UI)
- [NEW] Added the ability to load external Property Packages
- [NEW] Added solid fugacity config options to Property Packages
- [FIX] Fixed sorting of optimizer variable properties (Classic UI)
- [FIX] Fixed textbox text color on Property Package config editor (Cross-Platform UI)

Version 5.7 Update 11

- [FIX] Fixed PR/SRK volume translation correction for C1-C10, H2S, N2 and CO2
- [FIX] Restored Eto packages to v2.4.1 for Linux compatibility
- [FIX] Fixed splitter split ratio trackbar precision / added editable textboxes (Classic UI)
- [FIX] Fixed Flowsheet.AddObject() not working in automation mode

Version 5.7 Update 10

- [NEW] Exposing CAPE-OPEN object on CAPE-OPEN Unit Operation ('GetCAPEOPENObject()' method)
- [FIX] Fixed compound grid row double click (Classic UI)
- [FIX] Fixed Valve calculation for Liquid Service Kv mode

Version 5.7 Update 9

- [CHG] Changed Welcome Panel button icons (Classic UI)
- [FIX] Fixed ChemSep column mass/energy balance warnings
- [FIX] Restored GUI language selection (Classic UI)
- [FIX] Compound search textbox crash (Classic UI)
- [FIX] eNRTL fix
- [FIX] Electrolyte Flash warning message
- [FIX] Fixed Advanced Property Package Settings window not on top (Classic UI)
- [FIX] Fixed units mismatch on assay manager (Classic UI)
- [FIX] Other bug fixes

Version 5.7 Update 8

- [NEW] Highlight phase areas in Binary Envelope (Cross-Platform UI)
- [NEW] Context menu for charts (Cross-Platform UI)
- [NEW] Split Material/Energy Streams and Insert Recycles (Classic UI)
- [NEW] Order compound lists (Classic UI)
- [NEW] Exposing petroleum cold flow properties from utility (Classic UI)
- [FIX] Fixed solver infinite loop detection
- [FIX] Other bug fixes

Version 5.7 Update 7

- [NEW] Enhanced Phase/Binary Envelopes in Cross-Platform UI
- [FIX] Fixed compound adding by pressing ENTER on the search box (Classic UI)
- [FIX] Fixed Phase Identification Parameter in Phase Envelope
- [FIX] Fixed merged ToolStrips in Classic UI
- [FIX] Minor bug fixes and tweaks in Cross-Platform UI

Version 5.7 Update 6

- [NEW] IronPython Script Debugging (Classic UI)
- [CHG] Updated components info in about boxes
- [FIX] Fixed Custom Calculation Order not working (Classic UI)
- [FIX] Fixed Pressure units in Valve's Kv calculation mode
- [FIX] Other minor bug fixes

Version 5.7 Update 5

- [NEW] Added Python standard libraries
- [NEW] Enable/disable custom Touch Bar controls on macOS
- [CHG] Electrolyte flash enhancements
- [FIX] Fixed double conversion from string
- [FIX] Fixed remaining CefSharp processes after shutdown (Classic UI)
- [FIX] Fixed compound issues on Classic UI

Version 5.7 Update 4

- [NEW] New syntax-highlighting script editors on macOS and Linux (New UI)
- [FIX] Fixed editors not updating on Compound and Property Package/Flash Algorithm changes (New UI)
- [FIX] SLE-only Fixed binary envelope (Classic UI)

Version 5.7 Update 3

- [NEW] Spreadsheet cell formatting tools (Classic UI)
- [FIX] Fixed importing of property units to spreadsheet (Classic UI)
- [FIX] Fixed pressure drop on Gibbs and Equilibrium reactors

Version 5.7 Update 2

- [NEW] Structured object result reports (New UI)
- [NEW] User-defined expressions for velocity constants (Kinetic Reactions)
- [CHG] Redesigned reaction editors (New UI)
- [CHG] Redesigned flowsheet analysis tools (New UI)
- [FIX] Fixed PFD delayed connector drawing

Version 5.7 Update 1

- [NEW] Exposing additional reactor properties to tables and analysis tools
- [NEW] Shortcut selection buttons on table editors (Classic UI)
- [FIX] Fixed Electrolyte DB
- [FIX] Fixed pressure drop on Gibbs and Equilibrium reactors

Version 5.7

- [NEW] Electrolyte NRTL model for Sour Gas and Amine systems
- [NEW] Copy Flowsheet as image to clipboard
- [NEW] New Web Panel (Classic UI)
- [CHG] Redesigned Welcome Screen (Classic UI)
- [CHG] Redesigned Compound Selector (Classic UI)
- [CHG] Updated ChEDL Compound Database
- [CHG] Restored 'print flowsheet' function (Classic UI)
- [FIX] Fixed object cloning
- [FIX] Fixed SLE flash
- [FIX] Fixed english dynamic viscosity units
- [FIX] Fixed mirrored characters on flowsheet objects
- [FIX] Bug fixes

Version 5.6 Update 12

- [NEW] Change calculation order (Cross-Platform UI)
- [NEW] User-Defined (Python) Flash Algorithm
- [NEW] User can now override Unit Operation and Material Stream calculation routines using Python Scripts

Version 5.6 Update 11

- [NEW] Added the possibility to change the calculation order on Classic UI (hold Ctrl+Alt before solving the flowsheet)
- [NEW] User can now override K-value Fugacity, Enthalpy and Entropy calculations at Property Package level using Python Scripts
- [FIX] Fixed Side Draw flowrate input (Classic UI)

Version 5.6 Update 10

- [FIX] Fixed white background on Dark Mode (macOS)
- [FIX] Immiscible VLLE Flash fixes, restored missing compound selection

Version 5.6 Update 9

- [NEW] New Excel Add-In 'GetPropUnits' function (Windows only)
- [FIX] Fixed calculation of special properties (Excel Add-In)
- [FIX] Fixed Pipe Segment's Outlet P/T spec mode
- [FIX] Fixed some Classic UI issues with High-DPI displays

Version 5.6 Update 8

- [FIX] Fixed Flowsheet Unit Operation block
- [FIX] Fixed Spreadsheet mass/mole fraction writing

Version 5.6 Update 7

- [FIX] Fixed 'Create and Connect' buttons (Classic UI)
- [FIX] Fixed Heater/Cooler report (New UI)

Version 5.6 Update 6

- [NEW] Select Classic UI Flowsheet Renderer (CPU or OpenGL)
- [CHG] Added ChEDL compound database to Classic UI
- [FIX] Fixed Spreadsheet Table crash
- [FIX] Fixes to some flash algorithms
- [FIX] Other fixes and enhancements

Version 5.6 Update 5

- [NEW] Load FOSSEE Flowsheets and Samples from the File menu (Classic UI)
- [NEW] Customize Systems of Units on Simulation Settings Wizard (Classic UI)
- [NEW] Added ChemSep Column directly from the Object Palette
- [FIX] Other bug fixes and enhancements

Version 5.6 Update 4

- [FIX] Fixed loading of FOSSEE Flowsheets

Version 5.6 Update 3

- [FIX] Fixed Flowsheet Zoom
- [FIX] Fixed Petroleum Characterization

Version 5.6 Update 2

- [FIX] Fixed bugs in Gibbs and Equilibrium reactors
- [FIX] Fixed Oveerhead Vapor connection (Rig Dist Column)
- [FIX] Minor bug fixes and enhancements

Version 5.6 Update 1

- [FIX] Fixed bugs in Gibbs and Equilibrium reactors
- [FIX] Fixed Energy Recycle connection
- [FIX] Fixed some drawing issues
- [FIX] Minor bug fixes and enhancements

Version 5.6

- [NEW] Unified Process Flowsheet Drawing interface
- [CHG] Redesigned Distillation/Absorption Column connection editor
- [FIX] Fixed Steam Tables Enthalpy/Entropy calculation near saturation points
- [FIX] Fixed a regression in Nested Loops VLE Flash
- [FIX] Minor bug fixes and enhancements

Version 5.5 Update 1

- [CHG] Updated ChemSep database
- [FIX] Bug fixes

Version 5.5

- [NEW] Added an option to use legacy property editors
- [NEW] Unit tooltips on property editors
- [NEW] Random property units on floating tables
- [NEW] Added more Flash functions to Excel interface
- [NEW] Restored Command Line funcionality
- [CHG] Redesigned Compound Creator
- [FIX] Fixed PFR bugs
- [FIX] Exposing Script UO variables (CPUI)
- [FIX] Fixed reaction editors
- [FIX] Fixed Excel interface
- [FIX] Other bug fixes and enhancements

Version 5.4 Update 3

- [NEW] New Property Packages for CoolProp Incompressible Fluids & Mixtures
- [FIX] Fixed PFR viscosity calculation
- [FIX] Fixed a bug with Tx flashes

Version 5.4 Update 2

- [FIX] Fixed handling of solids by the Gibbs reactor
- [FIX] Other bug fixes

Version 5.4 Update 1

- [FIX] Bug fixes

Version 5.4

- [NEW] A new Global Flash Algorithm supporting one solid, one vapor and two liquid phases, is now the default one
- [NEW] Updated Inspector Window for Classic UI
- [CHG] Enhanced reliability of the liquid phase stability test, removes the need for stability search key compound selection
- [CHG] Missing NRTL/UNIQUAC Interaction Parameters warning only for non-zero compound amounts
- [FIX] Fixed broken sample simulations

Version 5.3

- [NEW] Support for Dark Mode on macOS Mojave (10.14)
- [NEW] Support for High DPI displays on Linux with configurable Scaling Factor (Cross-Platform UI)
- [NEW] Download and Open FOSSEE Flowsheets directly from DWSIM
- [NEW] Configurable warning for missing interaction parameters on Activity Coefficient-based Models
- [NEW] Cross-Platform UI users can now edit initial estimates for Distillation and Absorption Columns
- [CHG] Now requires Mono v5.14 or newer on Linux, which fixes many Classic UI (Windows Forms) glitches on this platform
- [CHG] Prevented unreliable UNIQUAC interaction parameters from loading
- [CHG] Bypass CAPE-OPEN Unit Operations on macOS and Linux
- [FIX] Minor bug fixes

Version 5.2 Update 22

- [CHG] Improved font rendering on Cross-Platform UI PFD Designer
- [FIX] Fixed stoichiometric coefficient input on reaction editor (Classic UI)

Version 5.2 Update 21

- [FIX] Fixed a regression in Heat Exchanger model

Version 5.2 Update 20

- [FIX] Fixed Absorption Column setup on Cross-Platform UI

Version 5.2 Update 19

- [FIX] Fixed a regression in Steam Tables Property Package

Version 5.2 Update 18

- [NEW] Liquid Viscosity Pressure Correction
- [FIX] Fixed Letsou-Stiel Liquid Viscosity estimation

Version 5.2 Update 17

- [CHG] Liquid Density calculation fixes and enhancements
- [FIX] Minor bug fixes

Version 5.2 Update 16

- [NEW] Exposed Gibbs Reactor Numerical Derivative Perturbation
- [FIX] Bug fixes (PFR, Orifice Plate)

Version 5.2 Update 15

- [CHG] Performance updates
- [FIX] Fixed Pipe Segment UO diameter unit conversion
- [FIX] Do not throw CAPE-OPEN UO 'Edit()' not implemented exception

Version 5.2 Update 14

- [NEW] Added support for OpenCL GPU acceleration on macOS and Linux
- [FIX] Fixed Classic UI Material Stream Editor

Version 5.2 Update 13

- [NEW] Enhancements to input textboxes
- [NEW] Enter math expressions on input textboxes

Version 5.2 Update 12

- [NEW] New Kv calculation mode for Valve model
- [NEW] User-Defined Pipe Wall Material
- [NEW] Unit locking mode for Spreadsheet (Classic UI)
- [FIX] Fixed a bug with Pump calculations
- [FIX] Fixed simulation comments not restoring correctly on Classic UI

Version 5.2 Update 11

- [NEW] Heat Exchanger thermal efficiency calculation mode
- [CHG] Material Stream editor updates (Classic UI)
- [FIX] Fixed Flowsheet Object cloning
- [FIX] Fixed Liquid Phase Enthalpy calculation for some Property Packages

Version 5.2 Update 10

- [FIX] Fixed a bug with the CAPE-OPEN UO Socket
- [FIX] Fixed Adjust Control Panel (Classic UI)
- [FIX] Fixed Update reminder

Version 5.2 Update 9

- [NEW] Added Floating Table for compound amounts in Material Streams
- [NEW] Copy data from chart objects
- [FIX] Fixed bugs with the PFR and Equilibrium Reactors
- [FIX] Fixed Adjust Control Panel (Classic UI)

Version 5.2 Update 8

- [NEW] Solution Inspector enhancements
- [FIX] Fixed loading of mobile-saved simulation files
- [FIX] Fixed a bug with the Equilibrium Reactor
- [FIX] Other bug fixes

Version 5.2 Update 7

- [FIX] Fixed a bug with the Compound Creator Wizard
- [FIX] Fixed a bug with the SVLE Flash Algorithm
- [FIX] CAPE-OPEN fixes
- [FIX] Fixed pipe segment diameter quick input (Classic UI)
- [FIX] Other fixes and enhancements

Version 5.2 Update 6

- [NEW] Added Quality Check to Petroleum Characterization Tools
- [CHG] Enhanced Petroleum Characterization Tools on Cross-Platform UI
- [CHG] Removed Update checkboxes on Classic UI
- [FIX] Fixed missing Expander on Cross-Platform UI
- [FIX] Bug fixes

Version 5.2 Update 5

- [NEW] Data copy from property tables to clipboard (Cross-Platform UI)
- [CHG] Limited the maximum mumber of simultaneous opened object editors
- [FIX] Fixed data copy from property table to clipboard (Classic UI)
- [FIX] Bug fixes

Version 5.2 Update 4

- [FIX] Bug fixes

Version 5.2 Update 3

- [FIX] Fixed a bug with the PFR model
- [FIX] Fixed a bug with the Heat Exchanger model
- [FIX] Fixed a bug with the Compound Separator model
- [FIX] Report tool fixes (Classic UI)
- [FIX] Touch Bar fix for macOS < 10.12.2

Version 5.2 Update 2

- [FIX] Fixed Python.NET issues on Linux and macOS
- [FIX] Fixed flowsheet object removal on Cross-Platform UI
- [FIX] Fixed error when connecting rigorous distillation column reboiler duty on Cross-Platform UI
- [FIX] Fixed a bug with the spreadsheet
- [FIX] Restored backup function on Classic UI
- [FIX] Fixed mouse wheel absent bug on Classic UI

Version 5.2 Update 1

- [CHG] Added more Solution Inspector model descriptions (NL SVLE Flash, Conversion Reactor, Compressor, Cooler, Expander, Heater, Mixer and Pump)
- [FIX] Fixed an issue with the Shell-and-Tube Heat Exchanger model
- [FIX] Fixed Material Stream Vapor Fraction editing on the New UI
- [FIX] Fixed an issue with the Nested Loops SVLE (Eutectic) PH/PS Flashes

Version 5.2

- [NEW] Solution Inspector - understand the models behind the simulation
- [NEW] Cross-Platform UI Enhancements: Drag-and-Drop to add Flowsheet Objects, object property editor Panels and much more
- [NEW] Added support for Touch Bar on MacBook Pro 2016/2017 models
- [NEW] Enhanced support for High DPI displays
- [NEW] Added support for neutral compounds on HetCat Reaction Expressions
- [NEW] Exposed Pipe Segment calculation results to analysis tools
- [NEW] Added support for Classic UI on macOS (work in progress)
- [NEW] Added an option to calculate Phase Enthalpies based on liquid phase Cp values on Activity Coefficient-based PPs
- [CHG] Relocated Flowsheet Solver Controls on the Classic UI
- [CHG] Exposing all flash specs on MS editor (Cross-Platform UI)
- [CHG] Updated the target version of .NET Framework to v4.7.1
- [CHG] Removed dependency of Mono Framework from macOS (OS X) version
- [FIX] Rigorous Column fixes for Liquid-Liquid Extraction
- [FIX] PFR zero-flow fix
- [FIX] Fixed Master Property Table not updating upon loading
- [FIX] Fixed Pipe Segment Quantity
- [FIX] Fixed Flash Algorithm temperature limits
- [FIX] Fixed Equilibrium Reactor calculation restart
- [FIX] Fixed issues with Petroleum Characterization Utilities

Version 5.1 Update 12

- [NEW] Exposed CSTR Outlet Temperature for Analysis tools
- [CHG] Updated method for calculating Cp and Cp/T integrals
- [FIX] Fixed ComboBox width for GTK# (Cross-Platform UI)
- [FIX] Fixed System of Units ComboBox selection not working (Classic UI)
- [FIX] Fixed Raoult's Law PP Entropy calculations
- [FIX] Pipe Profile fixes (Classic UI)

Version 5.1 Update 11

- [CHG] UI enhancements
- [FIX] Fixed CSTR and PFR heat balances
- [FIX] Fixed issues with Petroleum Characterization utilities
- [FIX] Fixed Raoult's Law entropy calculations

Version 5.1 Update 10

- [FIX] Fixed HetCat reaction support on CSTR
- [FIX] Fixed reaction temperature limits not working on Equilibrium and CSTR reactors
- [FIX] Fixed loading of duplicate compounds (Classic UI)

Version 5.1 Update 9

- [NEW] Exposed Pipe Segment hydraulic and thermal properties to analysis tools
- [NEW] Exposed Equilibrium Reactor convergence parameters
- [CHG] Classic UI updates
- [FIX] Fixed bugs with Compound Creator Wizard running on the Classic UI
- [FIX] Fixed a bug with the Gibbs Reactor

Version 5.1 Update 8

- [NEW] Added more information about errors listed in the log window (Classic UI)
- [FIX] Rewritten Conversion Reactor model
- [FIX] Fixed CSTR connections (New UI)
- [FIX] CoolProp fixes

Version 5.1 Update 7

- [NEW] Added support for Raspberry Pi 2/3 (Linux 32-bit ARM Platform)
- [NEW] Added a Natural Gas Water Saturator sample
- [CHG] Heat Capacity Difference workaround for SVLE Flash
- [FIX] Ordered list of cape-open objects in selector
- [FIX] Fixed CAPE-OPEN UO validation/calculation
- [FIX] Fixed a bug with valve sizing
- [FIX] Fixed missing temperature fields on Kinetic Reaction editor (New UI)

Version 5.1 Update 6

- [NEW] Added new sample flowsheet: NGPU with Turbo-Expansion (Windows only)
- [NEW] PFD enhancements (New UI): edit flowsheet object appearance, horizontal/vertical flip, rotation and other properties
- [FIX] Bug fixes

Version 5.1 Update 5

- [FIX] Fixed Sour Water model
- [FIX] Fixed a bug with the Flowsheet UO
- [FIX] Fixed molar flow separation spec in Compound Separator
- [FIX] Fixed Material Stream phase property cloning
- [FIX] Fixed section diameter conversion (Pipe Segment, New UI)

Version 5.1 Update 4

- [CHG] Updated CoolProp libraries (Windows/Linux)
- [FIX] Fixed Console Redirection (Classic UI)
- [FIX] Fixed issues with CoolProp Property Package
- [FIX] Fixed issues with CAPE-OPEN Property Package Socket

Version 5.1 Update 3

- [NEW] Exposed Plugins Interface to Cross-Platform UI
- [CHG] New procedure for calculation of dew points in Natural Gas properties Plugin
- [CHG] Improved compound compatibility with CoolProp Property Package
- [CHG] Nested Loops VLE Flash: forcing PH/PS fast mode off with single compound
- [FIX] Fixed issues with Formation Properties in Compound Creation tools
- [FIX] Fixed Flowsheet Solver not handling interconnected energy streams

Version 5.1 Update 2

- [CHG] Updated Compound Creator Wizard to get data from online sources
- [FIX] Exposing missing Rigorous Column specs (New UI)
- [FIX] Minor bug fixes

Version 5.1 Update 1

- [FIX] Fixed issues with the Classic UI on High DPI displays
- [FIX] Fixed inverted Material Stream list (New UI)
- [FIX] Fixed text flowsheet object removal (New UI)

Version 5.1

- [NEW] Simulation Setup Wizard (New UI)
- [NEW] Compound Creator Wizard
- [NEW] Calculated Phase Properties can now be overriden by the user
- [NEW] Force compound to be in the solid phase only
- [NEW] Added full profile information for Pipe Segment result reports (New UI)
- [FIX] Added missing CoolProp and Petalas-Aziz libraries for macOS

Version 5.0 Update 12

- [FIX] Fixed bugs in the SVLE flash algorithm
- [FIX] Fixed bugs in the Pipe Segment model
- [FIX] Fixed bugs in the CSTR editor (Classic UI)

Version 5.0 Update 11

- [NEW] Advanced EOS and ThermoC models are now exposed to Excel and CAPE-OPEN
- [CHG] Excel Add-In enhancements and bug fixes
- [FIX] Minor bug fixes

Version 5.0 Update 10

- [NEW] Added support for ThermoC Property Package
- [FIX] Fixed crashes during loading of simulations on macOS
- [FIX] Fixed Material Stream cloning on new UI
- [FIX] Fixed viscosity calculations for petroleum fractions
- [FIX] Fixed velocity units in Kinetic Reaction editor (new UI)

Version 5.0 Update 9

- [NEW] Anchored Property Lists
- [NEW] Flowsheet Charts
- [CHG] Updated syntax highlighting for macOS/Linux script editors
- [FIX] Minor bug fixes and enhancements

Version 5.0 Update 8

- [NEW] Added IPOPT libraries for macOS
- [NEW] Script Manager: Added an option to run scripts asynchronously
- [NEW] Added dynamic properties to Flowsheet
- [NEW] Redesigned Script Manager (New UI)
- [CHG] Removed FPROPS and PC-SAFT (original) Property Packages
- [FIX] Fixed logical block editors to include name/status (New UI)
- [FIX] Fixed floating property table behavior on macOS (New UI)
- [FIX] Added missing property editors for column solver methods and pump curves (New UI) 
- [FIX] Fixed HetCat reaction rate unit selector (New UI)
- [FIX] Fixed IPOPT link path on Linux
- [FIX] Fixed python script execution on Linux and macOS
- [FIX] Fixed some translation issues

Version 5.0 Update 7

- [FIX] Fixed loading Property Packages from the Advanced EOS Library on the new UI
- [FIX] Fixed missing translations 

Version 5.0 Update 6

- [NEW] Added hardware (OpenGL) renderer option for PFD area (accessible through 'Global Settings' > 'Flowsheet Renderer')
- [NEW] Added Mass/Energy balance check to Unit Operations ('Simulation Setup' > 'Settings')
- [FIX] Fixed new object placement on New UI
- [FIX] Fixed file extension when saving a simulation on the New UI
- [FIX] Fixed Log Window on Classic UI 
- [FIX] Fixed GTK# renderer on macOS
- [FIX] Reworked Sensitivity Analysis results viewing on New UI
- [FIX] Fixed solver selection missing from Rigorous Column editors on New UI

Version 5.0 Update 5

- [FIX] Fixed reporting issues on macOS/Linux
- [FIX] Fixed values of Enthalpy/Entropy/Cp on Material Stream result reports

Version 5.0 Update 4

- [NEW] Exposed Dynamic Properties to Sensitivity Analysis and Optimization utilities
- [NEW] Added ODS/ODT results reporting (New UI)
- [FIX] Load File/Spreadsheet fixes (Classic UI)
- [FIX] Fixed an error with the Sensitivity Analysis utility (New UI)

Version 5.0 Update 2/3

- [CHG] Updated Linux files
- [FIX] Added missing Orifice Plate Editor/Results
- [FIX] Fixed error on spreadsheet value writing
- [FIX] Fixed an issue with the Python Script UO on Linux

Version 5.0 Update 1

- [FIX] Fixed script selection/linking on new UI
- [FIX] Added missing WriteMessage() function to Flowsheet class on new UI
- [FIX] Fixed flowsheet mouse click issues on macOS platform

Version 5.0

- [NEW] New Cross-Platform User Interface (Windows/Linux/macOS)
- [NEW] Simulation Objects now feature Dynamic Properties
- [CHG] Reworked Classic interface to increase PFD area
- [CHG] Native libraries are now included on each platform-specific installer/package
- [FIX] Fixed Equation 107 in compound creator
- [FIX] Fixed ODE solver in PFR code
- [FIX] Various bug fixes and minor enhancements 

Version 4.3 Update 14

- [NEW] Exposed Gibbs Reactor convergence parameters for fine-tuning
- [FIX] Reactor model bug fixes
- [FIX] Fixed Compound Creator JSON export

Version 4.3 Update 13

- [NEW] Added Peng-Robinson interaction parameters for H2O/NH3/CO2/H2S systems
- [CHG] Updated Python Script subsystem
- [FIX] Sour Water model bug fixes
- [FIX] Fixed Equilibrium/Gibbs Reactor adiabatic calculation mode
- [FIX] Compound database loading fix
- [FIX] Fixed PR interaction parameter set retrieval

Version 4.3 Update 12

- [NEW] New samples: Gasoline & Biodiesel Combustion using Cantera
- [NEW] Custom ordering of Master Property Table items
- [NEW] Flowsheet Scripts now support Python.NET
- [FIX] Fixed management of Optimization and Sensitivity Analysis cases
- [FIX] Fixed a bug with the Gibbs Reactor solver 

Version 4.3 Update 11

- [NEW] Python.NET is now an option to parse Python scripts on the Script Unit Operation - enables 
        interoperability between DWSIM and a full Python 2.7 ecosystem
- [NEW] New Sample: Cantera (https://github.com/Cantera/cantera/wiki) Integration with DWSIM
- [FIX] Fixed a bug with the Gibbs Reactor

Version 4.3 Update 10

- [NEW] Quick-edit button for Systems of Units
- [CHG] Changed default number formatting
- [FIX] Flowsheet Solver fixes

Version 4.3 Update 8/9

- [CHG] Enhanced Gibbs Reactor model, now support multiphase chemical equilibrium
- [CHG] Updated Simultaneous Adjust convergence criteria to compare against individual tolerances
- [FIX] Fixed XML serialization of Strings
- [FIX] Fixed Poynting correction for supercritical fluids
- [FIX] Fixed Compound Separator mass balance issues

Version 4.3 Update 7

- [CHG] Redesigned Object Palette
- [FIX] Minor bug fixes

Version 4.3 Update 6

- [NEW] Pump Curve database system
- [FIX] Fixed Flowsheet Object cloning
- [FIX] Fixed issues when adding external compounds to existing simulations
- [FIX] Fixed issues with expression parsing for KDB compounds

Version 4.3 Update 5

- [NEW] Added 'Commercial Copper' to Pipe UO wall material selection
- [CHG] Changed Recycle mass flow error calculation
- [FIX] Fixed heat balance for the Conversion Reactor
- [FIX] Fixed initialization issues on Windows XP
- [FIX] Fixed bugs on CAPE-OPEN UO
- [FIX] Fixed bugs on Flowsheet UO
- [FIX] Fixed a bug on the Flowsheet Solver
- [FIX] Fixed a bug with the Orifice Plate UO Editor

Version 4.3 Update 4

- [NEW] Implemented Poynting Correction Factor for activity coefficient models, enabled by default
- [NEW] More German translations 
- [FIX] Fixed an issue with Nested-Loops immiscible flash algorithm
- [FIX] Fixed flowsheet drag-and-drop when running on Mono
- [FIX] Fixed solver deactivation after an infinite loop error message

Version 4.3 Update 3

- [CHG] Added an option to control decimal separator parsing for spreadsheet formulas
- [FIX] User compound database loading fix
- [FIX] Fixed issues with Material Stream cloning

Version 4.3 Update 2

- [FIX] Fixed an issue with Data Regression utility
- [FIX] Fixed a stack overflow error when cloning a Material Stream

Version 4.3 Update 1

- [FIX] Fixed issues with solid calculations
- [CHG] Moved Compound Data XML Exporting function to Pure Compound Property Viewer

Version 4.3

- [NEW] Import Compound from Online Databases (KDB, Chemeo, DDB GC Structure Info)
- [NEW] Import Compound from ChEDL Thermo Python Library (https://github.com/CalebBell/thermo)
- [NEW] Data Regression Tool: Import VLE data from Online KDB Database
- [NEW] Export/Import Compound data to/from JSON file format
- [NEW] Add objects to the flowsheet from the context menu
- [NEW] Spreadsheet Undo/Redo
- [NEW] Exposing Spec/Adjust properties
- [CHG] Data Regression Tool/Compound Creator UI design enhancements
- [CHG] Changed location of settings file for Mono environments to Documents Folder -> DWSIM Application Data
- [FIX] Fixed Spreadsheet data saving/loading when cell formula contains '>' or '<'
- [FIX] Fixed native libraries extraction procedures
- [FIX] Minor fixes and enhancements

Version 4.2 Update 3

- [NEW] Added support for the Advanced EOS Library
- [FIX] Fixed issue with flowsheet calculation when a Material Stream editor window is opened
- [FIX] Fixed issue when saving a simulation with scripts
- [FIX] Fixed issue with the Heat Exchanger model
- [FIX] Fixed a bug with the Simple LLE flash algorithm
- [CHG] Natural Gas plugin Water Dew Point calculation enhancements

Version 4.2 Update 2

- [FIX] Fixed outlet temperature in Gibbs/Equilibrium reactors
- [FIX] Fixed experimental regression data values not updating when changing units on Compound Creator
- [FIX] Fixed floating table positioning when close to flowsheet borders

Version 4.2 Update 1

- [CHG] Enhancements and fixes for Rigorous Column model solvers
- [FIX] Fixed issues with Material Stream editor

Version 4.2

- [NEW] Added support for COM/.NET Automation
- [NEW] Added string variable support to Script UO
- [CHG] Manage user databases directly from Excel Add-In Options window
- [FIX] Fixed Spreadsheet UO not reading input variables
- [FIX] Fixed issues with Steam Tables Enthalpy/Entropy calculations
- [FIX] Fixed Steam Tables liquid density calculation
- [FIX] Fixed a bug with Heat Exchanger Shell & Tube calculation mode
- [FIX] Other bug fixes and enhancements

Version 4.1 Update 12

- [FIX] Fixed translation issues
- [FIX] Fixed PH/PS Flash calculation through the Excel interface

Version 4.1 Update 11

- [NEW] More German translations
- [CHG] Updated Rigorous Column solvers (NS/IO)
- [FIX] Fixed CSTR editor issue

Version 4.1 Update 10

- [FIX] Implemented data validation for input tables (issue #147 https://sourceforge.net/p/dwsim/tickets/147/)
- [FIX] Fixed unwanted object dragging when 'Close Editors on Deselecting' is enabled (issue #154 https://sourceforge.net/p/dwsim/tickets/154/)
- [FIX] Fixed double array value check on XML serialization (issue #155 https://sourceforge.net/p/dwsim/tickets/155/)

Version 4.1 Update 9

- [FIX] Fixed a bug regression in binary envelope utility
- [FIX] Fixed PH-Flash with Raoult's Law Property Package
- [CHG] CSTR model updates

Version 4.1 Update 8

- [NEW] Updated CSTR model, now supports multiple phases and adds vapor outlet
- [CHG] Update Material Stream flow and composition after removing a compound
- [FIX] Fixed CAPE-OPEN UO Energy Stream connection
- [FIX] Fixed CAPE-OPEN UO error not breaking flowsheet calculation
- [FIX] Fixed CAPE-OPEN UO Array property handling
- [FIX] Fixed data storage for regression case
- [FIX] Fixed display of missing properties on tables
- [FIX] Minor bug fixes and enhancements

Version 4.1 Update 7

- [NEW] Enhanced compatibility with Wine on Linux/macOS
- [CHG] Changed default solver settings
- [CHG] Rewritten Simultaneous Correction and Inside-Out column solvers
- [FIX] Fixed heat balance of Conversion, Equilibrium and Gibbs reactors in Adiabatic Mode
- [FIX] Fixed issues with Flowsheet Block and Rigorous Column editors
- [FIX] Minor bug fixes and enhancements

Version 4.1 Update 6

- [FIX] Added missing libraries

Version 4.1 Update 5

- [FIX] Fixed bugs with Flowsheet and Gas-Liquid Separator Unit Operations

Version 4.1 Update 4

- [FIX] Fixed Recycle convergence issues

Version 4.1 Update 3

- [FIX] Fixed an issue with the Material Stream editor
- [FIX] Fixed CUDA GPU code loading

Version 4.1 Update 2

- [FIX] Fixed Solid Phase Enthalpy/Entropy calculation for some Property Packages
- [CHG] Steam Tables Property Package can now be used in simulations with multiple compounds

Version 4.1 Update 1

- [FIX] Fixed conversion reactor expression parsing

Version 4.1

- [NEW] Added the ability to load, edit and save simulations created on mobile devices (Android/iOS)
- [NEW] Material Stream editor enhancements
- [NEW] Biodiesel production sample
- [NEW] Added more thermophysical phase properties: Isothermal Compressibility, Bulk Modulus, Joule-Thomson Coefficient, Speed of Sound, Internal Energy, Gibbs Free Energy and Helmholtz Free Energy 
- [NEW] New Compound properties menu in Material Stream editor, added Infinite Dilution Diffusivity Coefficients
- [CHG] Updated Molarity/Molality input mechanism
- [FIX] General bug fixes

Version 4.0 Update 35

- [FIX] Fixed bugs with the Rigorous Column model

Version 4.0 Update 34

- [FIX] Fixed PFR & CSTR reaction heats

Version 4.0 Update 33

- [FIX] Fixed bugs with the Compound Creator
- [FIX] Fixed a bug with assignment of formation properties when loading user compounds

Version 4.0 Update 32

- [FIX] FIxed a bug with the Material Stream editor

Version 4.0 Update 31

- [FIX] CAPE-OPEN PP interface workaround for ChemSep
- [FIX] Fixed Sensitivity Analysis variable units
- [CHG] Orifice Plate diameter input

Version 4.0 Update 30

- [NEW] Added the ability to display charts on another window, zoomed copy and save
- [NEW] New Welcome Screen
- [FIX] Fixed PFR/CSTR heat balance
- [FIX] Fixed bugs with the Compound Creator

Version 4.0 Update 28/29

- [FIX] Added missing library from previous update

Version 4.0 Update 27

- [FIX] PFR/CSTR bug fixes
- [FIX] Fixed liquid density for user-defined compounds

Version 4.0 Update 26

- [CHG] CoolProp database compounds can now be used with most Property Packages
- [FIX] Fixed bugs with the CoolProp Property Package
- [FIX] Fixed Shortcut and Rigorous Column connection editors

Version 4.0 Update 25

- [FIX] Fixed bugs with the Steam Tables Property Package

Version 4.0 Update 24

- [FIX] Fixed Splitter Mass/Mole Flow Spec mode

Version 4.0 Update 23

- [FIX] Fixed Steam Tables property calculation on supercritical region
- [FIX] Other minor fixes

Version 4.0 Update 22

- [FIX] Fixed liquid phase reactions on Equilibrium reactors
- [FIX] Fixed Outlet Pressure units on Expander editor

Version 4.0 Update 21

- [FIX] Fixed writing of Spreadsheet Variables to Flowsheet
- [FIX] Fixed some unit conversions
- [CHG] More German translations

Version 4.0 Cumulative Update 2 (Update 20)

Cumulative Update 2 (Update 20) includes all changes from Update 1 to 19 as well as:

- [FIX] Fixed Petroleum Characterization utilities not working
- [CHG] More German translations

Version 4.0 Update 19

- [FIX] Fixed Specification Block calculation
- [FIX] Fixed Solid Phase Enthalpy calculation on Activity Coefficient models

Version 4.0 Update 16/17/18

- [FIX] Fixed PR calculation bug when adding compounds after creating a simulation
- [FIX] Fixed Steam Tables Enthalpy/Entropy calculation
- [FIX] Fixed Rigorous Column Reboiler/Condenser Pressure setting
- [FIX] Fixed Splitter Editor ratio sliders
- [CHG] More German translations

Version 4.0 Update 15

- [FIX] Fixed Steam Tables Property Package
- [FIX] Fixed input for Material Streams connected to Recycles
- [FIX] Fixed Script Editor auto-completion

Version 4.0 Update 14

- [FIX] Fixed number precision loss on saved XML files

Version 4.0 Update 13

- [FIX] Fixed cryptographic issues on FIPS-compliant systems
- [FIX] Fixed opening sample files on read-only installations

Version 4.0 Update 12

- [CHG] Exposing convergence tolerances in Pipe Segment editor

Version 4.0 Update 11

- [FIX] Fixes to Extended UNIQUAC, Sour Water and Steam Tables Property Packages
- [FIX] Fixed Energy Stream connection to Pipe Segment UO

Version 4.0 Cumulative Update 1 (Update 10)

Cumulative Update 1 (Update 10) includes all changes from Update 1 to 9 as well as:

- [FIX] Fixed Electrolyte PVF Flash

Version 4.0 Update 9

- [FIX] Fixed command buttons not showing in Data Regression Utility

Version 4.0 Update 8

- [FIX] Electrolytes subsystem stability and reliability enhancements
- [FIX] Fixed Material Stream, Heater/Cooler, Adjust and Spec editors
- [FIX] Minor bug fixes and enhancements

Version 4.0 Update 7

- [FIX] Fixed Excel Add-In 'CalcProp' function for mass-based properties

Version 4.0 Update 6

- [NEW] Added an option to hide solid phase from list of present phases (for ChemSep compatibility)
- [NEW] Sour Water PP: Added an option to ignore vapor fraction bounds during flash calculations

Version 4.0 Update 5

- [FIX] Fixed missing Compound Spec selection on Rigorous Column editor
- [FIX] Fixed non-converging samples
- [FIX] Fixed bugs in the Flowsheet UO

Version 4.0 Update 4

- [FIX] Fixed loading of DWSIM 3.x simulations with logical blocks
- [FIX] Fixed bugs in the Flowsheet UO

Version 4.0 Update 3

- [FIX] Fixed Gibbs Reactor Editor
- [FIX] Fixed Pipe insulation k calculation
- [FIX] Fixed Material Stream editor composition Clear/Equalize buttons

Version 4.0 Update 2

- [FIX] Fixed issues with Adjust and Simultaneous Adjust Solver

Version 4.0 Update 1

- [FIX] Fixed issues with Adjust and Spec logical blocks

Version 4.0 Release

- [FIX] Fixed enthalpy and entropy calculation for Activity Coefficient-based Property Packages

Version 4.0 Release Candidate 2

- [FIX] Fixed Material Stream flowrate editing
- [FIX] Other bug fixes and enhancements

Version 4.0 Release Candidate 1

- [NEW] Petalas-Aziz pressure drop calculation model now available for Windows 64-bit and Linux 32/64-bit
- [CHG] Updated documentation
- [CHG] Updated CoolProp library to v6.0.0
- [CHG] Pipe Segment editor enhancements
- [FIX] Compound Creator fixes
- [FIX] Other bug fixes and enhancements

Version 4.0 Preview 4

- [FIX] Fixed missing Shortcut Column editor
- [FIX] Restored user-defined interaction parameter funcionality
- [FIX] Fixed ideal gas enthalpy/entropy calculation
- [FIX] Other bug fixes and enhancements

Version 4.0 Preview 3

- [FIX] Bug fixes

Version 4.0 Preview 2

- [NEW] Excel Add-In ribbon menu
- [CHG] Redesigned Material Stream editor
- [FIX] Various bug fixes and enhancements

Version 4.0 Preview 1

- [NEW] Update User Interface
- [NEW] Automatic Updates
- [NEW] Flowsheet utilities: Split/Merge Energy/Material Streams, Resize Objects, Search Bar, Add Rectangle
- [NEW] Export Report data to ODT/ODS files
- [NEW] Heat Exchanger Pinch Point calculation mode
- [NEW] Pipe Segment ambient temperature gradient
- [CHG] Calculation speed improvements up to 50%
- [CHG] Changed Property Tables (Floating, Simple, Master and Linked) behavior
- [CHG] Utilities are now linked to Flowsheet Objects, can be added multiple times and saved/restored with simulation files
- [FIX] Many bug fixes and improvements

Version 3.7 Build 5981

- [FIX] Bug fixes to reactor models
- [FIX] Bug fix for Nested Loops VLLE and Simple LLE flash algorithms
- [FIX] Fixed a bug in the Data Regression utility
- [FIX] Fixed pipe wall conductivity calculation
- [FIX] Fixed CAPE-OPEN Property Package Manager 64-bit registration

Version 3.7 Build 5965

- [NEW] Added more optimizer options to Data Regression utility and Gibbs Minimization flash algorithm
- [NEW] Added the capability of creating electrolyte compounds to the Compound Creator
- [NEW] Added interaction parameter bounds to the Data Regression utility
- [FIX] Several bug fixes and enhancements to PFR and CSTR models
- [FIX] Minor bug fixes

Version 3.7 Build 5952

- [CHG] Changed target .NET Framework to v4.0 for Windows XP compatibility
- [FIX] Bug fixes

Version 3.7 Build 5905

- [NEW] Implemented inline unit conversion for Property Grid
- [NEW] Script Manager comment/uncomment/indent lines
- [CHG] flowsheet object selection rectangle now works from all directions
- [CHG] Updated cut/paste shortcut key behavior
- [FIX] Bug fixes and enhancements

Version 3.7 Build 5901

- [NEW] Added Undo/Redo capability for Flowsheet Objects, Compounds and Property Packages
- [NEW] Added cross-simulation Cut/Copy/Paste capability for Flowsheet Objects
- [NEW] New 'Edit' menu
- [NEW] Added data copy button to Spreadsheet and Material Stream list (Mono only)
- [NEW] Added SRK fugacity GPU calc routine
- [CHG] Minor changes and UI enhancements
- [FIX] Fixed Spreadsheet UO calculation taking too long to finish
- [FIX] Fixed Nested Loops PT/PV Flash mismatch for single-compound mixtures 
- [FIX] General bug fixes

Version 3.6 Build 5884

- [FIX] Performance enhancements and bug fixes

Version 3.6 Build 5876

- [NEW] DWSIM now runs in 64-bit mode on 64-bit operating systems. To run in 32-bit mode, start "DWSIM_32.bat"
- [NEW] New Pipe calculation modes: Specify Outlet Pressure / Outlet Temperature
- [NEW] Sour Water Property Package
- [CHG] Updated User Interface 
- [CHG] Enabled CoolProp Property Package for 64-bit Linux
- [CHG] Changed XML report style
- [FIX] Various stability enhancements and bug fixes when running in Mono mode

Version 3.5 Build 5800

- [NEW] IAPWS-08 Seawater Property Package
- [NEW] Black-Oil Property Package
- [NEW] Debug Object tool
- [CHG] Enhanced Flowsheet Solver to increase calculation speed 
- [CHG] Enhanced Compound Creator to handle black-oil fluids
- [CHG] Updated flowsheet drawing code, added new alignment tools
- [FIX] General bug fixes and optimizations

Version 3.4 Build 5740

- [NEW] Added Spreadsheet Cell support to Sensitivity Analysis and Optimization tools
- [NEW] 'Power' specification added to Pump model
- [NEW] New Heat Exchanger calculation mode
- [NEW] Added API help link to script editors
- [NEW] Added 'Replace' function to compounds added to the simulation
- [NEW] Added an option to backup file when saving an existing simulation
- [CHG] Replaced script editing component to enable code intellisense (Windows only)
- [CHG] Reworked Electrolyte Flash algorithms
- [FIX] Fixed Liquid Phase Enthalpy calculation in Activity Coefficient-based PPs
- [FIX] Fixed Gibbs reactor energy balances
- [FIX] General bug fixes and optimizations

Version 3.4 Build 5644

- [NEW] Added support for Heterogeneous Catalytic reactions
- [NEW] UNIFAC Interaction Parameter Regression Tool
- [NEW] Custom UO input and output variables
- [NEW] Mouse double-click on flowsheet objects opens specific property editor windows
- [NEW] Added three new sample flowsheets
- [CHG] New Welcome Screen
- [CHG] Human-readable error messages
- [CHG] Flowsheet UO compound mapping
- [CHG] Copy and Paste EOS interaction parameters
- [CHG] Minor usability enhancements 
- [CHG] Changed Reid Vapor Pressure calculation procedure
- [FIX] Implemented limiter for parallel conversion reactions
- [FIX] Spec Op general fixes
- [FIX] Fixed conversion and equilibrium reactor expression parsing
- [FIX] General bug fixes

Version 3.4 Build 5608

- [NEW] NIST-MODFAC Property Package (http://trc.nist.gov/TDE/Help/TDE103b/NIST-Modified-UNIFAC-AC-Model.htm)
- [NEW] Model Comparison in Binary Enevelope Utility
- [NEW] New Flowsheet Solver modes
- [NEW] Linked Spreadsheet Table
- [NEW] Activate/Deactivate Flowsheet Objects
- [NEW] Added Input and Output Variables to Custom (Script) Unit Operation
- [NEW] Restore previous successful flowsheet solutions
- [NEW] Equilibrium calculations now use Henry coefficients for non-condensables 
- [NEW] Added support for CAPE-OPEN Array Parameter type
- [NEW] Mouse double-click now opens specific windows for some unit operations
- [NEW] Added window docking menu for Mono compatibility
- [NEW] Export simulation compounds to XML user database
- [CHG] Excel UO is now Spreadsheet UO, supports ODS files and runs on Linux
- [CHG] Speed enhancements for calculations with UNIFAC-type Property Packages
- [CHG] Flash Algorithm "Fast" option is now a Property Package parameter
- [CHG] Changed Flowsheet UO subflowsheet display mode to dockable
- [CHG] Parallelized phase identification routine loop
- [CHG] Optimized Recycle code
- [CHG] Improved Lee-Kesler root finding
- [CHG] New object palette icons
- [FIX] Corrected some Hydrate calculation models
- [FIX] Fixed GPU multithreading lockups
- [FIX] Fixed Sum Rates Absorption Column solver
- [FIX] Minor bug fixes and enhancements

Version 3.3 Build 5517

- [NEW] Flowsheet Unit Operation
- [NEW] Redesigned Nested Loops VLLE flash algorithm
- [NEW] Fast/Rigorous option mode for Nested Loops VLE flash algorithm
- [NEW] Timed simulation script events
- [NEW] Updated Plugin Interface (IUtilityPlugin2), includes new generic function which can be called by scripts
- [CHG] Updated/Redesigned CoolProp interface
- [CHG] Autosave scripts when saving flowsheet
- [FIX] Fixed Heat of Vaporization calculation for ChemSep compounds
- [FIX] Fixed bugs in the PSV sizing utility
- [FIX] General bug fixes and code optimizations

Version 3.3 Build 5488

- [NEW] Excel Unit Operation
- [NEW] IronPython Script Manager
- [CHG] Flowsheet drawing optimizations
- [CHG] Added Energy Stream requirement to Vessel UO to maintain energy balance consistency
- [CHG] Added a confirmation message to add units systems from simulation files
- [CHG] Sensitivity Analysis Utility GUI adjustments
- [CHG] CAPE-OPEN Property Package adjustments
- [CHG] Added Material Stream's phase mole flow information to property grid
- [FIX] (T)xy, (P)xy binary diagram fixes
- [FIX] Fixed Command Line mode issues
- [FIX] Fixed bugs in the Compound Creator utility
- [FIX] Fixed Rigorous Column stage naming
- [FIX] Fixed proxy settings for new version check
- [FIX] Fixed isolated Material Stream not calculating with "Calculate All" command
- [FIX] Minor bug fixes

Version 3.2 Build 5398

- [CHG] Cleaned exception information in log window
- [FIX] General fixes to Parallel CPU/GPU calculations
- [FIX] General fixes and stability enhancements to Three-Phase Flash Algorithms
- [FIX] Fixed Interaction Parameter XML restoring bug
- [FIX] Fixed Recycle Op not updating mole flows
- [FIX] Fixed a report display bug in CAPE-OPEN Unit Operation

Version 3.2 Build 5390

- [NEW] Triangular LLE Phase Envelope Utility
- [NEW] User Compound Database Management Tool
- [NEW] Material Stream data copy through the PFD context menu
- [NEW] Added Enthalpy/Entropy/Cp calculation method selection to Activity Coefficient-based Property Packages.
- [NEW] Added support for hydrate calculations in equilibrium with gas phase only
- [NEW] New interpolation methods for distillation column initial estimates of temperature, vapor and liquid flows
- [CHG] Pure Component Property Viewer improvements
- [CHG] Updates to Help system
- [CHG] Updates to stability tests on three-phase flash algorithms
- [FIX] Implemented missing methods for XML saving/loading of Watch Items
- [FIX] Fixed bugs in the Electrolytes subsystem
- [FIX] Gibbs Reactor model fixes
- [FIX] Minor bug fixes and UI tweaks

Version 3.2 Build 5349

- [NEW] Implemented Pressure-Enthalpy (PH) and Pressure-Vapor Fraction (PVF) Flash algorithms for Electrolyte Property Packages
- [NEW] Added an option to restore Material Streams' default properties
- [NEW] Added "Ignore Vapor Phase" property to the Tank Unit Op
- [CHG] Changed Units System persistence to XML format
- [CHG] Updated calculation procedures in the Petroleum Cold Flow Properties utility
- [CHG] Steam Tables Property Package now works with Water compound from ChemSep database
- [FIX] Restored table property values after loading simulation from a XML file
- [FIX] Minor bug fixes

Version 3.2 Build 5309

- [NEW] Added hydrate calculation method option to the phase envelope utility
- [CHG] Enhanced hydrate models to correctly support hydrocarbons that don't form hydrates

Version 3.2 Build 5296

- [NEW] New Phase Identification Algorithm based on the work of Venkatarathnam et al (http://dx.doi.org/10.1016/j.fluid.2010.12.001)
- [NEW] Enhanced Phase Envelope Utility now shows hydrate curves, dry-basis dew points for wet natural gas mixtures and phase identification boundary for PR and SRK EOS
- [NEW] Added Motor Octane Number (MON) and Methane Number (MN) properties to the Natural Gas Properties Plugin
- [NEW] New flash calculation spec added to the Separator Vessel model
- [CHG] Enhanced NRTL/UNIQUAC interaction parameter estimation procedures, can now estimate temperature dependency
- [CHG] Enhanced flash algorithm initialization
- [CHG] All three-phase flash algorithms now calculate true tree-phase saturation points if required
- [CHG] Enhanced Hydrate Formation Utility with faster calculation times and ChemSep compound support
- [CHG] Updated UNIFAC/MODFAC Property Packages' configuration dialog with UNIFAC group information
- [FIX] Fixed reporting tool
- [FIX] Minor bug fixes

Version 3.1 Build 5265

- [FIX] Mono Runtime compatibility fixes
- [FIX] Fixed Spreadsheet bugs
- [FIX] Fixed bugs in the Adjust and Set logical operations
- [FIX] Fixed PV/TV Flash temperature search limits
- [FIX] Fix for sensitivity analysis window resizing
- [CHG] Updated quickview table
- [CHG] Fixed zoom level of the quickview table at 100%

Version 3.1 Beta Build 5259

- [NEW] Rewritten flowsheet solver for faster calculation times and recycle optimization
- [NEW] CoolProp Property Package (www.coolprop.org)
- [NEW] Simulation Configuration Wizard
- [CHG] Redesigned Online Help file
- [CHG] Activity Coefficient-based Property Packages now default to Ideal Vapor Phase modeling
- [CHG] Properties like Viscosity, Thermal Conductivity and Surface Tension are now calculated using experimental data whenever available
- [CHG] Enhanced Pure Compound Property Viewer to show all T-dependent properties
- [FIX] Restored compatibility with pre-3.0 binary format simulation files (*.dwsim)
- [FIX] Small interface updates and general bug fixes

Version 3.0 Build 5212

- [FIX] Fixed Material Stream molar/volumetric flow input through the Property Grid.

Version 3.0 Build 5209

- [FIX] Fixed ratios not being set in the Splitter Op.
- [FIX] Fixed a small bug in Gibbs PH flash calculation.

Version 3.0 Build 5206

- [NEW] New Nested-Loops Three-Phase algorithm
- [FIX] Various fixes and stability/reliability enhancements for the flash algorithms
- [FIX] Minor bug fixes.

Version 3.0 Build 5162

- [NEW] Added a new "Stream Flow Spec" operation mode for the Splitter Unit Operation.
- [CHG] Workaround for CAPE-OPEN terminate call error during flowsheet close event.
- [CHG] Updated Cudafy.NET.dll to v1.26, compiling CUDA code with CUDA SDK 5.5 and Visual C++ 2012 Express.
- [CHG] Added a trivial solution check to the Gibbs PT flash algorithm.
- [FIX] Fix for zeroing mass and mole flow through CAPE-OPEN calls.
- [FIX] Workaround for Gibbs PT-Flash algorithm reaching maximum number of iterations (happens on single phase regions).
- [FIX] Fixed XML serialization of Double and Single data types.
- [FIX] Minor bug fixes.

Version 3.0 Build 5154

- [NEW] Excel Interface: added functions to return interaction parameters stored in DWSIM for a given binary / model.
- [NEW] Excel Interface: saving and reading settings to/from INI file (stored in "My Documents\DWSIM Application Data") for improved compatibility.
- [FIX] Inside-Out Flash: fixed resulting vapor composition in three-phase PT-Flash.
- [FIX] Separator Vessel: fixed equilibrium calculation for a single compound mixture.
- [FIX] Flowsheet Solver: fixed flash calculation for single compound not following the defined specification.
- [FIX] Fixed equilibrium calculation routines to handle single-compound streams.
- [FIX] Exposing more temperature-dependent pure compound properties through Excel and CAPE-OPEN interfaces.
- [FIX] Excel Interface: Added a function to return compound constants as loaded from the database files.
- [FIX] Fixed a small bug in mixture vapor pressure calculation.
- [FIX] UNIQUAC model: fixed infinite dilution activity coefficient calculation.
- [FIX] Data Regression utility: fixed images not showing in database management buttons.

Version 3.0 Build 5145

- [CHG] Changed the XML simulation loading code, now keeps loading information even if it finds errors in the XML structure
- [CHG] Changed ChemSep database initial directory setting for Excel compatibility if it doesn't find it through registry (defaults to [dwsim]\chemsepdb\chemsep1.xml)
- [FIX] Fixed XML loading of Sensitivity Analysis and Optimization Cases

Version 3.0 Build 5142

- [NEW] User Interaction Parameter database system for NRTL and UNIQUAC models (work in progress)
- [CHG] Compounds and Property Packages can now be added with a double mouse click
- [FIX] Fixed bug #13: Steam Tables - gas-liquid equilibrium in adibatic expander (https://sourceforge.net/apps/mantisbt/dwsim/view.php?id=13)
- [FIX] Fixed bug #14: Sensitivity Analysis Definition cannot be saved (https://sourceforge.net/apps/mantisbt/dwsim/view.php?id=14)
- [FIX] Fixes to the CAPE-OPEN subsystem
- [FIX] Fixed validation of PT-flash calculations
- [FIX] Fixed a bug in the PH-Flash calculation with Gibbs 3P algorithm
- [FIX] Fixed mixing rule for liquid density
- [FIX] Fixed some bugs in the Shortcut Column model
- [FIX] Binary Envelope - y axis scale adjusted to x axis in Txy and Pxy diagrams

Version 3.0 Build 5114

- [NEW] Temperature-dependent VLE/LLE regression for NRTL/UNIQUAC interaction parameters
- [NEW] Excel Interface: created new functions that accept an initial estimate for temperature and pressure calculations
- [CHG] Users can now specify the gibbs energy delta tolerance for validation of flash calculation results
- [CHG] Welcome Screen: Button "Samples" opens a dialog with samples directory selected instead of displaying samples directory.
- [CHG] Enhanced stability of the three-phase Gibbs Minimization flash algorithm
- [FIX] Fixed enthalpy and entropy calculation through Excel interface
- [FIX] Fixed CSTR and Shortcut Column models
- [FIX] Minor bug fixes and enhancements

Version 3.0 Build 5065

- [CHG] Exposed more properties of the Distillation Column to Adjust, Set, Report and Optimization tools
- [FIX] Fixed Excel Thermo Interface
- [FIX] Fixed Material Stream cleaning through CAPE-OPEN commands
- [FIX] Fixed inverted sign on Russell's IO duties results
- [FIX] Fixed stage efficiency on Russell's IO solver
- [FIX] Fixed some Spanish translations
- [FIX] Fixed XML loading of Pipe, Shortcut Column and Master Property Table

Version 3.0 Build 5031

- [NEW] Added Aqueous Electrolyte systems simulation support with two new Property Packages: LIQUAC* and Extended UNIQUAC
- [NEW] New Unit Operations for Solid-handling simulations: Solids Separator and Continuous Cake Filter
- [NEW] Unified code base and single executable for .NET/Mono, compiled for CLR v4.0
- [NEW] New XML simulation file format for full compatibility between platforms (Windows/Linux/OS X)
- [NEW] New Parallel Calculations engine with support for multicore CPUs and CUDA/OpenCL-capable GPUs
- [NEW] 'Copy Data to Clipboard' function added to flowsheet objects
- [CHG] Stability enhancements to Rigorous Column model and Boston-Britt Inside-Out solver
- [CHG] Report tool now fully supports Excel Spreadsheet file format
- [CHG] Added more material stream composition input options: Mass/Mole Flows, Standard Liquid Volumetric Fractions, Molarity and Molality (for electrolyte simulations)
- [CHG] Mixer and Separator Vessel models now supports up to six inlet streams
- [CHG] NRTL/UNIQUAC Interaction Parameters are now temperature-dependent
- [CHG] All Activity coefficient models now include an option to model the Vapor Phase as ideal. The Data Regression utility also supports this option in order to regress data to find the interaction parameters accordingly
- [CHG] The Compound Creator was enhanced to include more Joback/UNIFAC groups, Element information and Solid Phase properties estimation, including temperature-dependent ones (Cp, Density). The regression graphs now show calculated properties for every temperature dependent property
- [CHG] Phase Envelope utilities now have cancellation support
- [CHG] The Binary Envelope Utility was enhanced to show every kind of equilibrium line supported by DWSIM (VLE, LLE, SLE and Critical)
- [CHG] The Data Regression utility now supports fixing some interaction parameters, enhanced LLE /SLE regression
- [CHG] The Pure Compound Property viewer now includes molecular properties, solid properties and property tables
- [FIX] Lots of bug fixes and minor enhancements

Version 2.1 Build 4819

- [FIX] Fixed empty property grid after adding an object to the flowsheet
- [FIX] Fixed Binary Envelope utility "index out of bounds" error
- [FIX] Fixed unit system not being updated after loading from file
- [FIX] Fixed NRTL parameter estimation in the Data Regression utility
- [FIX] Fixed vapor pressure parameters not being saved in the Compound Creator
- [FIX] Fixed NRTL/UNIQUAC parameter estimation between compounds from mixed databases
- [FIX] Fixed boiling point calculation instability in the Binary Envelope utility when two liquid phases are present
- [FIX] Fixed key compound list for instability test not being updated after adding/removing a compound from the simulation
- [FIX] Fixed object property sorting in the Sensitivity Analysis utility
- [FIX] Fixed German translation for the "Advanced" section in Thermodynamics config screen 
- [FIX] Fixed Critical Temperature calculation in the Compound Creator when Normal Boiling Point isn't selected to be calculated by UNIFAC/Joback
- [FIX] Fixed Adjust error function units
- [CHG] Phase Envelope utility is now set to show all calculated points even when an error occurs
- [CHG] Saved file name is now displayed in the window title for Regression and Compound Creator cases

Version 2.1 Build 4768

- [CHG] Various enhancements added to the Binary Envelope utility

Version 2.1 Build 4767

- [CHG] New Material Streams are now added to the flowsheet at standard conditions (25 C, 1 atm, 1 kg/s)
- [CHG] Enhanced stability of the Three-Phase Flash algorithms when there is no vapor phase
- [CHG] More stable NRTL parameter estimation through UNIFAC (fixed alpha12 at 0.3)
- [FIX] Fixed flowsheet page setup for printing
- [FIX] Fixed system of units saving and loading on German and Spanish GUI languages

Version 2.1 Build 4764

- [NEW] Added user-defined units and other minor enhancements/bug fixes to the Compound Creator
- [CHG] Added a message box to warn the user when NRTL/UNIQUAC parameter estimation with UNIFAC method fails
- [CHG] Added an error message to the Information Window when Bubble/Dew point calculation fails
- [FIX] DWSIM now throws an exception when an UNIFAC interaction parameter is not found for a binary during an activity coefficient calculation
- [FIX] Fixed Master Table property list when changing locale setting
- [FIX] Fixed Material Stream's compound mass and mole flow units when displayed on tables and reports

Version 2.1 Build 4762

- [CHG] Added UNIQUAC parameter input to the Compound Creator
- [CHG] Added data point information to the Compound Creator regression viewer
- [FIX] Fixed Compound Creator filename and checkbox persistence

Version 2.1 Build 4761

- [CHG] Enhanced Compound Creator with UNIFAC group pictures and the ability to enter equation coefficients for temperature-dependent properties.
- [CHG] Updated UNIFAC groups and interaction parameters with data from http://www.aim.env.uea.ac.uk/aim/info/UNIFACgroups.html
- [FIX] Fixed CSTR/PFR models

Version 2.1 Build 4753

- [NEW] Added support for multiple dependent variables to the Sensitivity Analysis utility
- [FIX] Fixed Rigorous Column outlet streams' compound mass fractions
- [FIX] Fixed single-compound inlet stream calculation error
- [FIX] Fixed Sensitivity Analysis flowsheet restoring

Version 2.1 Build 4715

- [NEW] Added German translation for the Compound Creator utility (by Gregor Reichert) 
- [FIX] Fixed Material Stream specification not being honored when changing mixture composition
- [FIX] Fixed Pipe Hydraulic Editor form resizing and length/diameter units
- [FIX] Fixed ChemSep database loading in CAPE-OPEN mode
- [FIX] Fixed Data Regression utility
- [FIX] Fixed Heater/Cooler outlet temperature specification bug

Version 2.1 Build 4698

- [CHG] Enhanced Element Matrix and Initial Estimates editor for the Gibbs Reactor

Version 2.1 Build 4680

- [NEW] Save selected object properties to text file
- [FIX] Fixed PFR, CSTR and Pump models
- [FIX] Fixed instability on the Nested Loop PH Flash code
- [FIX] Fixed pressure unit conversion from barg to Pa

Version 2.1 Build 4606

- [CHG] COSMO-SAC database loading is now done only on-demand instead of during startup
- [CHG] Petalas-Aziz pressure drop model now uses a native library by the authors

Version 2.1 Build 4605

- [NEW] Simultaneous Adjust Solver
- [NEW] Added the option to edit pure compound properties through the Pure Compound Properties utility
- [NEW] Added automatic calculation of PR and SRK Peneloux volume translation (shift) coefficients for pseudocomponents
- [FIX] Several fixes to the Pipe Segment (and pressure drop) model, includes Joule-Thomson cooling option
- [FIX] Fixed drawing of Adjust's line connectors

Version 2.1 Build 4602

- [NEW] Added Peneloux volume translation support for PR and SRK Property Packages (Configure Property Package > General Options > Use Peneloux Volume translation => set to 1)
- [FIX] Fixed material stream composition editing in commmand line mode
- [FIX] Fixed ambient temperature not being set on Thermal Profile Editor (Pipe Segment)

Version 2.1 Build 4589

- [CHG] Enabled calculation of material streams when there is no mass/mole flow
- [FIX] Fixed mixer calculation when some of the inlet streams have no flow
- [FIX] Fixed a bug with the mass balance in the gas-liquid separator

Version 2.1 Build 4569

- [NEW] Save/Restore simulation states
- [NEW] Capture flowsheet snapshot and send to clipboard
- [FIX] Fixed command line run mode
- [FIX] Fixed heat capacity coefficients generated by the Compound Creator
- [FIX] Minor fixes to petroleum charact. utilities

Version 2.1 Build 4534

- [FIX] More fixes and enhancements to the flash algorithms
- [FIX] Fixed a bug in the excel interface
- [NEW] Added "reset settings" functionality by pressing Shift during startup

Version 2.1 Build 4526

- [NEW] Added Lua scripting support
- [FIX] Further fixes and improvements to the flash algorithms
- [FIX] Fixed ChemSep column operation with pseudocomponents/hypotheticals
- [FIX] Fixed Zc/Vc calculation for pseudocomponents
- [FIX] Fixed some bugs in the CAPE-OPEN Thermo interfaces

Version 2.1 Build 4513

- [FIX] Enhanced stability and reliability for Pressure-Enthalpy flash calculations

Version 2.1 Build 4503

- [NEW] FPROPS Property Package (needs testing)
- [NEW] Gibbs Minimization (experimental stage!), Hybrid Nested Loops / Inside Out flash algorithms
- [NEW] Added convergence information (error value, time taken and iteration count) for all flash algorithms
- [FIX] Fixed IO PH/PS flash calculation for single compounds
- [FIX] Fixed Property Grid issues with some unit operations and Spanish language
- [FIX] Fixed a bug with energy stream connection to rigorous columns

Version 2.1 Build 4466

- [NEW] Added custom object ordering feature to the Master Table
- [NEW] Added more mole flow units of measure
- [NEW] Added the possibility of removing multiple compounds from the simulation at once
- [FIX] Fixed ChemSep database registry search
- [FIX] Minor translation fixes

Version 2.1 Build 4463

- [FIX] Fixed calculation of ideal gas heat capacity for petroleum fractions

Version 2.1 Build 4452

- [NEW] Petroleum Assay Manager (store/reload/import/export bulk and distillation characterization assay data)
- [NEW] Master Property Table object ordering by property or name ascending/descending
- [NEW] PFD Zoom All, Pan (Shift + Left mouse button)
- [NEW] Area unit conversion to the Heat Exchanger
- [FIX] Fixed PFD Select and Center Object

Version 2.1 Build 4442

- [NEW] Added the Master Property Table to display grouped properties from objects of the same type
- [NEW] Added save-to-image flowsheet feature
- [NEW] Added bubble and dew points to Material Stream's property list
- [NEW] Added the capability of editing custom system of units
- [NEW] Added a keyboard shortcut (Ctrl+E) to edit material stream compositions
- [NEW] Added the capability of showing/hiding table items from the Property Grid

Version 2.1 Build 4438

- [CHG] Changed Adjust variables' units to match the ones in the selected system of units
- [FIX] Fixed custom system of units not being restored
- [FIX] Fixed Adjust behavior
- [FIX] Fixed Flowsheet printing
- [FIX] Fixed Steam Tables Property Package PVF/TVF stream spec calculation
- [FIX] Fixed Bubble and Dew points not being shown if the stream state is single phase
- [FIX] Fixed WFP donation window always showing
- [FIX] Fixed duplicate Separator Op in the Object Palette

Version 2.1 Build 4422

- [CHG] Overall speed and usability improvements
- [NEW] Added drag-and-drop support for opening simulations/cases from Windows Explorer

Version 2.1 Build 4416

- [CHG] Includes ChemSep Lite 6.90, now with 400+ compound database and 40 compounds/300 stages Column model
- [NEW] Includes PRSV2 Property Package with Van Laar-type mixing rule (original PRSV2 w/ Margules MR is now PRSV2-M)
- [FIX] Fixed PRSV2 compresibility factor calculation

Version 2.1 Beta Build 4410

- [NEW] New Property Package: Peng-Robinson-Stryjek-Vera 2 (PRSV2)
- [CHG] Added missing data estimation feature to the Data Regression Utility
- [CHG] Enhanced Unit Set Creator to start with units from the current system

Version 2.1 Beta Build 4407

- [CHG] Added LLE support and initial estimates calculation using UNIFAC structure to the Data Regression Utility
- [CHG] Changed density input from Specific Gravity to API Gravity on the Dist. Curves Characterization Utility
- [FIX] Fixed solver not recalculating outlet streams
- [FIX] Fixed infinite volumetric flow on first Material Stream calculation through the property grid
- [FIX] Fixed Adjust and Spec Ops not showing anything on the property grid

Version 2.1 Beta Build 4404

- [NEW] Added the Compound Creator Utility and corresponding user database structure (work in progress)
- [NEW] Added a Binary Data Regression utility (work in progress)
- [NEW] Added feature request #3409646 (Name given to Material Objects)
- [CHG] Rewritten solver logic increases calculation speed by 35% (Cavett sample)
- [FIX] Fixed Lee-Kesler Cp/Cv calculation
- [FIX] Fixed Distillation Curves Petroleum Characterization Utility
- [FIX] Fixed Pipe Segment model overall HTC calculation and liquid phase volume retrieval
- [FIX] Fixed Spanish translation of the Object Palette
- [FIX] Fixed bug #3409641 (Call to Terminate missing)
- [FIX] Fixed bug #3409637 (Collection Count method called twice in a row)
- [FIX] Fixed bug #3409628 (ICapeUtilities queried twice in a row)

Version 2.0 Build 4258

- [FIX] Fixed unit conversion from lbmol/h to mol/s
- [FIX] Fixed empty compound list array when adding DWSIM Property Packages to CAPE-OPEN simulators
- [FIX] Fixed calculation of activity coefficient when requested from external components (Excel/CAPE-OPEN)
- [FIX] Fixed Energy Stream parameter list (CAPE-OPEN)

Version 2.0 Build 4252

- [FIX] Fixed Compressor and Expander models for single component simulations
- [FIX] Fixed a bug that caused DWSIM to throw an exception on startup related to user-created unit systems
- [FIX] Fixed the negative temperature input bug on Heater and Cooler models

Version 2.0 Build 4251

- [FIX] Fixed the reference state for enthalpy and entropy calculations

Version 2.0 Build 4249

- [NEW] Excel Interface for Equilibrium and Property calculators
- [FIX] Minor bug fixes

Version 2.0 Build 4235

- [FIX] Fixed Shell and Tube Heat Exchanger shell side pressure drop calculation
- [NEW] Added an option to save simulations with password protection
- [CHG] Centralized flowsheet drawing surface (PFD)

Version 2.0 Build 4225

- [FIX] Fixed Shell and Tube Heat Exchanger model
- [FIX] Fixed Units of measure in Watch Panel
- [CHG] Changed update checker to show only a non-obtrusive link on the status panel

Version 2.0 Build 4220

- [NEW] Added a set of shapes for CAPE-OPEN Unit Operations in the flowsheet
- [FIX] Fixed CAPE-OPEN compliancy of the Steam Tables Property Package 
- [FIX] Corrected CAPE-OPEN Report Window behavior

Version 2.0 Build 4207

- [NEW] Support for CAPE-OPEN Unit Operations, Property Packages (1.0/1.1) and Plugins (Flowsheet Monitoring Objects)
- [NEW] DWSIM Property Packages can now be exposed to external CAPE-OPEN compliant simulators
- [NEW] Inside-Out Three-Phase (VLLE) Flash Algorithm
- [NEW] PC-SAFT (without association term) Property Package
- [NEW] UNIFAC Property Package with Liquid-Liquid interaction parameters
- [NEW] Liquid-Liquid Extractor operation mode for the Absorption Column
- [NEW] Three-Phase separation mode for the Vessel
- [NEW] ChemSep database automatic loading
- [NEW] Watch window - allows property monitoring from different objects at the same time
- [NEW] CAPE-OPEN Unit Reports window - view output from CAPE-OPEN Unit Operations
- [NEW] Updated flowsheet drawing theme
- [NEW] 'Send Error Info' button added to the Unhandled Exception window
- [NEW] New version checking tool - informs the user when a new version becomes available and downloads the setup file
- [FIX] General bug fixes and speed improvements

Version 1.8 Build 4101

- [NEW] 'Fouling Factor' calculation mode for the Heat Exchanger Shell and Tube model
- [NEW] Added non-linear solver IPOPT to the Optimizer
- [NEW] DWSIM now reads experimental liquid density and liquid thermal conductivity data for ChemSep components (enabled by default)
- [NEW] Added multiple selection capability to the flowsheet to enable moving multiple objects at once
- [NEW] Added a 'Snap to Grid' capability to the flowsheet for better object alignment
- [CHG] Reactivated flowsheet navigation through the arrow keys
- [CHG] Reactivated the quick connect tool on the flowsheet
- [CHG] General Heat Exchanger model improvements
- [FIX] Fixed 'lbmol/h' unit conversion from SI to English

Version 1.8 Build 4080

- [NEW] Model for rating Shell and Tube Heat Exchangers
- [NEW] Scripting support for pre- and post- Unit Op calculations
- [NEW] Console Output and Calculation Queue windows
- [NEW] "Fast mode" switch for Inside-Out Flash calculations

Version 1.8 Build 3947

- [NEW] Paste from Excel function (Ctrl-V) added to the Composition Editor
- [FIX] Fixed liquid density and water content calculations in Peng-Robinson IWVT Property Package
- [FIX] Fixed Grayson-Streed fugacity calculation
- [CHG] Added ChemSep component support to the COSMO-SAC Property Package

Version 1.8 Build 3938

- [NEW] New converter in Property Grid for some units (temperature, pressure, flow rates, etc.)
- [NEW] New gauge pressure units
- [FIX] Fixed a cut/paste bug in the script editor
- [FIX] Fixed wrong molar/mass fraction values in flowsheet tables

Version 1.8 Build 3922

- [NEW] COSMO-SAC Property Package based on the JCOSMO library (http://code.google.com/p/jcosmo/)
- [CHG] Improvements to the Custom UO script editor
- [CHG] Updated Plugin Interface definition

Version 1.8 Build 3908

- [NEW] Added IronPython, IronRuby, VBScript and JScript scripting support
- [NEW] Added a new Unit Operation: Custom UO, which lets the user run scripts as an unit operation calculation routine

Version 1.7 Build 3875

- [NEW] Added German translation by Rainer Gollnitz

Version 1.7 Build 3868

- [NEW] Interface definition for external plugins
- [FIX] Updated Rigorous Column solvers (Inside-Out and Simultaneous Correction)
- [FIX] Updated Critical Point calculation

Version 1.7 Build 3850

- [NEW] Lee-Kesler-Pl�cker Property Package
- [FIX] Fixed K-value calculation call in the Sum Rates method for solving Absorption Columns
- [FIX] Fixed IO Flash calculation in single phase region
- [FIX] Fixed Critical Point calculation with PR and SRK Equations of State
- [FIX] Fixed portions of GUI language that were not being set on the first run

Version 1.7 Build 3840

- [NEW] Gibbs Reactor model (vapor phase only) with two solving methods: reaction extents and direct minimization
- [NEW] New global settings for Property Packages: Flash Algorithm and Calculate Bubble/Dew points
- [NEW] New approach for equilibrium calculation: Inside-Out by Boston and Britt
- [NEW] Added an option to adjust Rackett Parameters and Acentric Factors to match SG and NBP in Petroleum Characterization Utilities
- [NEW] New Quick Settings toolbar: Unit system and number formatting
- [NEW] New menu gives quick access to DWSIM Tools
- [NEW] Added the option to select stream component amounts as properties to show on PFD tables
- [CHG] Completely rewritten Equilibrium Reactor model
- [CHG] Updated ChemSep database loading code to support ChemSep 6.62
- [FIX] Fixed an exception when working with pump curves to calculate pump power
- [FIX] Fixed a bug in temperature calculation with the Steam Tables Property Package

Version 1.6 Build 3756

- [FIX] Fixed Conversion Reactor calculation with more than one reaction in parallel
- [FIX] Fixed Separator Vessel calculation under normal flash settings (Force PH flash option not selected)

Version 1.6 Build 3752

- [NEW] Component Separator Unit Op
- [NEW] Orifice Plate Unit Op
- [CHG] Improvements to the Optimizer, new solvers, more control options
- [CHG] Changed object insertion method from strip buttons to menu items, enhanced object palette to include new view modes
- [FIX] Fixed problems with rigorous column stream connections
- [FIX] Fixed Pump curves feature
- [FIX] Fixed Shortcut Column unhandled exception

Version 1.6 Build 3676

- [NEW] Added new rigorous column specification options
- [NEW] New rigorous column solving method: Napthali-Sandholm Simultaneous Correction (SC)
- [NEW] Added curves support to the Pump unit op
- [NEW] Added expression support to the Sensitivity Analysis Utility
- [FIX] Corrected Cooler and Heater heat exchanged sign
- [CHG] Various Flowsheet improvements (new font and color scheme, new table style, calculation indicator, improved connector drawing algorithm) 
- [CHG] General improvements to the IO Method, new configuration options
- [CHG] Added co/countercurrent flow direction selector to the Heat Exchanger
- [FIX] Fixed Pipe heat loss calculations
- [FIX] Fixed some translation errors
- [FIX] Removed degree symbol from Celsius temperature unit to improve compatibility with foreign languages
- [FIX] Fixed PH Flash setting in Thermo & Reactions configuration section not being effective
- [FIX] Optimizer/Sensitivity utilites: Fixed Material Streams' molar and volumetric flow changes not being effective
- [FIX] Fixed temperature calculations in the Steam Tables property package
- [FIX] Fixed Heat Exchanger Area calculation
- [FIX] Fixed Pipe properties not showing when the GUI language is set to Spanish

Version 1.6 Build 3618

- [FIX] Fixed control placement in the composition editor when using Spanish locale settings

Version 1.6 Build 3605

- [NEW] Added Spanish GUI translation (many thanks to Abad Lira and Gustavo Le�n!)
- [NEW] Added a Multivariate, Constrained Optimization utility
- [NEW] Added a Sensitivity Analysis utility supporting up to 2 independent variables
- [NEW] Added "command-line run mode" (read the documentation for more details)
- [NEW] Added a 'Write to the Flowsheet' capability to the Spreadsheet
- [NEW] New Property Packages: Chao-Seader, Grayson-Streed, Modified UNIFAC (Dortmund) and Peng-Robinson with support for immiscible water and Volume Translation
- [NEW] New Energy Recycle unit operation
- [NEW] Added more units for the most commom properties (temperature, pressure, etc.)
- [NEW] Added code to display a message when the flash algorithm converges to the trivial solution
- [CHG] Redesigned UNIFAC group structure to include all available groups
- [CHG] Report can now show all properties from all objects in the flowsheet
- [CHG] Removed single-phase and phase change limitations from the Heat Exchanger
- [CHG] Property Package selection interface now groups packages by type
- [CHG] Changed component selection interface
- [FIX] Fixed bugs and made minor changes to the code/interface

Version 1.5 Build 3399

- [FIX] Corrected Ideal Gas Enthalpy/Entropy calculation for CheResources and ChemSep database components
- [FIX] Corrected heat duty sign in Equilibrium Reactor
- [FIX] Corrected a unit inconsistency in Rigorous Column heat balances

Version 1.5 Build 3398

- [NEW] Added component volumetric fraction / volumetric flow information to Material Streams
- [NEW] Added a liquid density calculation mode to EOS-specific Property Packages (EOS or Rackett) - this also affects partial volume calculations
- [FIX] Fixed bug #2750848 (null reference error when adding components)
- [FIX] Fixed the 'Recalculate All' calculator feature - it wasn't recalculating input streams
- [FIX] Fixed some errors in the Equilibrium Reactor calculation routine
- [FIX] Fixed some errors when connecting product streams to Absorbers
- [FIX] Added a default value of zero for the UNIFAC groups in the Component Creator to avoid null reference errors

Version 1.5 Build 3377

- [NEW] New Calculator features: Break Calculation, Recalculate All and Clear Queue List
- [NEW] Added information about calculation time
- [FIX] Fixed positioning of rigorous column connections
- [FIX] Fixed UNIFAC Property Package configuration error
- [FIX] Fixed rigorous column 'Decalculate' routine
- [FIX] Fixed stability curve (phase envelope utility) calculation issues
- [FIX] Rigorous columns are now recalculated when editing properties in modal windows
- [CHG] Changed calculator behavior so the interface is more responsive

Version 1.5 Build 3372

- [FIX] Object selection by mouse dragging now updates the property grid correctly
- [FIX] Changed liquid viscosity mixing rule (for multicomponent systems)
- [FIX] Fixed an error in liquid mixture surface tension calculation
- [FIX] Fixed null Viscosity error in C7+ characterization tool
- [FIX] Fixed PRLK Property Package configuration error
- [FIX] Fixed a bug in rigorous column condenser connections
- [FIX] Fixed n-Butane database parameter (liquid viscosity)
- [FIX] Fixed rigorous column full reflux condenser behavior
- [FIX] Fixed vessel and tank null object reference error
- [CHG] Speed improvements in column IO method

Version 1.5 Build 3353

- [NEW] Redesigned component database system
- [NEW] Added two new Property Packages: NRTL/Peng-Robinson and UNIQUAC/Peng-Robinson
- [NEW] Added support for loading ChemSep(TM) databases
- [NEW] Added a tool to characterize petroleum fractions from ASTM/TBP distillation curves
- [NEW] Added a tool to insert user-defined components
- [NEW] Added the ability to use multiple property packages in a single simulation
- [NEW] Dockable help window with localized tips
- [NEW] New Unit Operations: Distillation Column, Absorption Column, Refluxed Absorber and Reboiled Absorber
- [NEW] Rigorous Column solving methods: Bubble-Point, Sum-Rates and Inside-Out
- [NEW] New utility for calculation of Petroleum Cold Flow Properties
- [CHG] Surface Tension is now correctly listed as a liquid phase property
- [CHG] Redesigned splash and welcome screens
- [FIX] Fixed high-pressure vapor viscosity calculation
- [FIX] Fixed liquid viscosity calculation error when supercritical components are present
- [FIX] Fixed flash calculation vapor fraction initialization error (should avoid some impossible solutions)
- [FIX] Fixed culture-specific error related to Property Package parameter storage
- [FIX] Fixed calculation of vapor phase thermal conductivity
- [FIX] Fixed a bug in internal calculation of heat capacity ratio
- [FIX] Fixed MRU filelist

Version 1.4

- [NEW] Added three new Unit Operations: Shortcut Column, Equilibrium Reactor and a basic Heat Exchanger
- [NEW] Added three new utilities: PSV/Vessel Sizing and Spreadsheet
- [CHG] New drag-and-drop feature for adding objects to flowsheet
- [CHG] Some cosmetic changes in the PFD
- [CHG] The critical point utility was modified to calculate multiple critical points when they exists. It's (still) not perfect, but it should work well in most cases.
- [CHG] Petroleum Characterization Utility: temperature-dependent properties are now calculated only when requested, greatly improving the speed of the pseudocomponent creation process.
- [FIX] Corrected the PFD object numbering bug

Version 1.3

- This version is the first to be released under the GPL v3 license
- Added support for English language and translation. Contact the developer for more information.
- Added reactions (conversion, kinetic, equilibrium) and reactors support (Conversion, PFR, CSTR)
- Removed Krypton Toolkit controls in order to mantain consistency of the GUI as a whole
- English reporting now works correctly

- Corrected many other bugs from the previous version
