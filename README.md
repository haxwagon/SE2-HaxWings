# HaxWings

Single-player flight test for Space Engineers 2 4.1.1.97. This requires the SDK block project and the matching gameplay plugin. The local Shipyard launcher includes both in **Shipyard with mods - Copy**.

## First airplane

1. Test in atmosphere. Search **HaxWings** in G, choose a group, and use **R** for size. Point fixed wing chevrons toward the nose. On telescoping wings the arrow points outboard. Fit identical left and right panels with their lifting faces up.
2. Start with straight panels near the center of mass. Put stabilizers behind it. The hinged trailing edge of a vertical stabilizer can act as a rudder. Use a gyro as a backup while tuning.
3. Use a nose wheel forward of the center of mass and a wide pair of main wheels just behind it. Start with the same gear size and mechanism on all three. Check that the fuselage clears the ground and that the deployed wheels share a ground plane.
4. Use the ship’s normal thruster controls. Disable inertial dampeners for the glide test. Leave **Thrust Overload Warning** on in the cockpit to test wing support. Automatic deflects the control surfaces in response to your pitch, roll and yaw inputs. Neutral holds them flush. Telescoping wings respond at partial and full extension, and center during travel.
5. Start with a straight taxi and brake test. Increase airspeed before pitching up gently. At height, reduce thrust, compare a shallow glide with a steeper descent, and watch for a stall at excessive pitch. Lower the gear early enough to verify every unit is down.

## Flight path marker

The amber wings and center dot mark the cockpit nose. The mint zero line shows level flight perpendicular to natural planetary gravity. Pitch marks are 5° apart, with numbers every 10° and dashed marks below level. In both cockpit and third-person views, up to three short marks stay near the amber nose marker. Looking away from the nose hides the ladder. The velocity ring moves independently.

When seated in atmosphere and moving at least 1 m/s, look for a mint ring with two wings and a short upright stroke. It marks your grid’s direction of motion relative to the world. In a crosswind the ring shows the ground track. The wings use airspeed. A marker below the nose means the actual path is lower than the nose points. It follows the camera in first and third person, turns into a chevron at the screen edge and hides behind the camera or when the HUD is hidden.

## Cockpit warning

HaxWings adds the part of your wings’ lift that opposes gravity to the engine support used by the cockpit’s **Thrust Overload Warning**. Wings can be on the cockpit grid or on connected grids. Banking reduces vertical support. The warning can return as you slow down, stall or retract your wings.

SE2’s ship connections determine which grids fly together, including mechanical joints and locked connectors. All locally owned dynamic grids contribute mass and rotational inertia, including grids without wings. The solver applies one combined change in motion about the shared center of mass and preserves movement at the joints. Disconnecting a grid removes its weight and wing support. An assembly attached to a static grid or a grid outside your ownership receives no flight impulse.

With the stock SE2 4.1.1.97 settings, supporting 100% of the weight prevents a new warning. If the alarm is already sounding, reach 110% briefly to clear it. The cockpit still decides when to warn based on vertical motion, pilot input and its half-second delay. You can disable the warning per cockpit in Control Panel. The warning adjustment leaves thrust override, dampeners and flight physics unchanged.

## Runway speeds

The table shows the airspeed needed to support the listed mass at 1 g, air density 0.87, 8° angle of attack and neutral control surfaces. One pair means one wing on each side. Extended wings are fully deployed. Allow extra airspeed for rotation, climbing and turns. Wind changes ground speed.

| Wing arrangement | Aircraft mass | Straight | Clipped | Swept | Extended straight | Extended swept |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| One Small pair | 5,000 kg | 212 km/h | 248 km/h | 261 km/h | 99 km/h | 117 km/h |
| One Medium pair | 5,000 kg | 95 km/h | 111 km/h | 117 km/h | 63 km/h | 73 km/h |
| Two Medium pairs | 10,000 kg | 95 km/h | 111 km/h | 117 km/h | 63 km/h | 73 km/h |
| One Large pair | 20,000 kg | 95 km/h | 111 km/h | 117 km/h | 77 km/h | 89 km/h |

For a 5,000 kg plane with one Medium straight pair, wing support alone balances weight at about 175 km/h with the nose level and 110 km/h at 5° on a level flight path.

### Heavy aircraft example

At 146,291 kg, density 0.83 kg/m³ and effective downward acceleration 19.62 m/s², one Large straight telescoping pair supports the weight at 300 km/h and 8° angle of attack. These are model estimates in still air with neutral surfaces. In thinner air or a bank, increase speed, span or incidence. Leave a margin for maneuvers.

| Airspeed | Angle of attack | Extension per side for level flight |
| ---: | ---: | ---: |
| 300 km/h | 8° | 100% |
| 350 km/h | 5° | 99% |
| 400 km/h | 3° | 99% |
| 450 km/h | 3° | 78% |
| 500 km/h | 3° | 63% |
| 600 km/h | 3° | 44% |
| 700 km/h | 3° | 32% |
| 800 km/h | 3° | 25% |
| 900 km/h | 3° | 20% |
| 1,080 km/h | 3° | 14% |

## How flight works

Cut the throttle with dampeners off. At the same airspeed, angle of attack and air density, the wings still carry the same load. The engines stop pushing, drag slows you down and lift falls as you lose airspeed. Lower the nose enough to trade altitude for speed. Angle of attack is the angle between the chord and the air-relative flight path. A level nose in a descent can still have positive angle of attack.

Banking tilts the lift vector with the wing. In a coordinated level turn, vertical lift is `L cos(bank)` and sideways lift is `L sin(bank)`. At 60° you need twice the total lift to hold altitude, which takes about 41% more airspeed if the lift coefficient stays constant. Rolling to 90° sends the lift sideways. Pulling harder eventually stalls the wings.

### What the solver measures

1. At each panel's quarter chord, air-relative velocity is `v + ω × (point − center of mass) − wind`. Project onto the nose and upper normal of the mounted panel. Spanwise slip adds a small drag force and contributes no lift. Local rotation changes the airflow across the two wings.
2. For forward and upward components `u` and `w`, use `q = ½ρ(u² + w²)`, `α = atan2(−w, u)` and [lift](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/lift-equation/) `L = q S CL`. Area S is the exposed planform in m². The trailing edge counts once. Panels still inside a case have zero area. Lift is perpendicular to local airflow and span. Doubling area doubles lift at equal flow. Doubling speed quadruples dynamic pressure. Lift also depends on the changing coefficient.
3. The attached-flow fraction is `f = 1 / (1 + ((1 − cos α) / 0.04)³)`. The lift coefficient is `0.72 sin(2α) + f (C₀ + 3.21 sin α)`. Cambered panels use C₀ = 0.34. Stabilizers and trailing edges use zero. Lift rolls off smoothly as airflow separates.
4. Profile drag uses `0.032 + 0.035 CL² + (1 − f)(1.2 sin² α + 0.06)`. A deflected blade adds hinge drag. Induced drag uses `CL² / (π × 0.82 × √(1 + AR²))`, with aspect ratio based on the exposed area and span of the row. The allowance for fuselage gaps approaches one extra combined panel width. Each section combines its flap and main surface before squaring CL.
5. All wing types use a common force multiplier of 18.24. Aircraft mass affects acceleration and inertia. The aerodynamic coefficients depend on local airflow and geometry. At equal density and incidence, doubling airspeed quadruples the calculated forces before the physics safety limits.
6. SE2 applies thruster impulses, dampeners, gravity and stock wind forces. HaxWings adds panel loads at their actual positions, plus gear and parachute drag. The solver recalculates panel airflow up to eight times per frame for large wings and long lever arms. A 65 ms control response smooths small inputs while preserving full travel. The simulator limits linear and angular changes separately and checks that aerodynamic impulses cannot add net kinetic energy in the moving air frame. It does not simulate wake shielding, hull airflow, ground effect or compressibility.

### Reproducing the flight checks

Use a 5,000 kg reference plane, one medium straight pair with centers 5 m apart, 1 g, density 0.87 kg/m³, still air, 8° incidence to airflow and neutral surfaces. These isolated calculations omit the rest of the ship and assume pitch trim. The tests exercise SE2's impulse math without launching the game.

| Condition | Expected result |
| --- | --- |
| Powered level flight with thrust along the nose | 93.7 km/h with 7.06 kN thrust. The tilted engine supplies about 0.98 kN vertically. |
| Immediate throttle cut | 48.07 kN of wing lift remains against 49.05 kN of weight. Speed starts to decrease. |
| Steady glide with no thrust | 94.1 km/h, about 129.4 m forward and 18.8 m down in five seconds. |
| 30° bank with initial vertical lift equal to weight | 101.7 km/h, 5.66 m/s² sideways and 140.8 m instantaneous turn radius. Drag slows an unpowered turn. |

In a separate zero-thrust test, the same reference plane starts at 216 km/h. The test adjusts incidence to hold altitude as the plane turns. After two seconds it reaches 202 km/h flying straight, 200 km/h at 45° of bank and 198 km/h at 60°. A descending plane can hold or gain speed as it loses altitude. The solver uses actual lift and airflow to calculate drag at any throttle setting.

The flight checks also release pitch for ten seconds with the center of mass 0.407 m forward of the wing centers. This is a trim point for that isolated pair. Tail position, payload and other forces move the trim point on a real build.

For troubleshooting, look for **Flight** in the HaxWings log. Compare airspeed with wing flow, vertical lift with local gravity, and sideways lift during a bank. The log includes forward speed, lateral RMS speed across the main wings, climb rate relative to the air, rotation about local vertical, thrust, dampeners and limiter values. Compare the aerodynamic speed change with gravity along the flight path to see how much a descent offsets drag. Each grid records up to 600 samples per session while moving. Sampling increases during a skid.

### Turning and trimming

Use **Automatic** for a first flight. A vertical **stabilizer** behind the center of mass provides yaw stability without a constant sideways pull. Its trailing edge acts as a rudder. Horizontal surfaces well aft act as elevators. Forward surfaces reverse their deflection for the same pitch input. Outboard surfaces near the center of mass give strong roll control. Select **Yaw**, **Pitch** or **Roll** to restrict a surface to one axis. A cambered wing turned upright also produces side force with the controls centered.

Keep a gyro available during tuning. The pilot commands the surfaces even with the gyro off, but they need airflow. During a bank, follow the turn with the nose. Sideways motion contributes little lift. The model applies lateral resistance at the trailing edge of each cambered wing, including rotation and wind. This does not steer the nose automatically or hold altitude.

## What to build

| G group | Choices | Use |
| --- | --- | --- |
| Atmospheric wings | Straight, clipped left/right, swept left/right, stabilizer | Integrated elevators, rudders or ailerons. Stabilizers have a symmetric airfoil. |
| Telescoping wings | Straight left/right and swept left/right | Stowed width 0.5 m. No lift until exposed. Surfaces work at partial extension and center while moving. |
| Parachutes | Parachute hatch | Manual drag braking or automatic altitude trigger |
| Landing gear | Fixed, straight down, 45° left/right and side left/right | Enable steering on any gear. Wheels roll freely. |

### Variable span and event controllers

Select both telescoping wings in the Control Panel. **Minimum length** is where **Retract** stops and **Maximum length** is where **Extend** stops. Length is the exposed span of one wing measured from its case. Zero closes the shutters. A positive minimum keeps that much wing exposed. Mixed sizes use a percentage. Editing a stop past the wing moves it to the nearest allowed length. **Pause** or a blockage holds the actual position. After clearing an obstruction, command travel again.

For example, set both medium wings to 2 m minimum and 4.5 m maximum. Use a stock **Grid Linear Speed** event to **Retract** both above your cruise threshold. Use a second, lower speed threshold to **Extend** both for approach. Leave a gap between the thresholds so the wings do not keep reversing. For full stowage, lower the minimum to zero and retract. Use **Block Piston Distance** to trigger actions from the actual extension in metres. Check that both sides reached the desired length.

**Extend pair** and **Retract pair** command every matching telescoping wing of that type and size on the same grid. Each follows its own limits and checks obstructions independently. Lift and drag use the exposed panel area, local airflow, atmospheric density, wind and angular velocity. Reducing span can increase induced drag for a given required lift. Verify cruise and approach speeds on your design.

Mount the case on any of its five faces without a yellow door seam. Gliders stow in a 0.5 × 0.5 m case. Small, Medium and Large cases are 1.5, 2.5 and 4 m long. Leave 3.41, 5.12 or 8.52 m clear on the deployment side, respectively. The yellow seam marks two hinged doors. They open before any panels slide out. The trailing edges center before the panels slide back inside and the doors close. If blocked, clear the obstruction and command the wing again.

Every wing has its own control surface. The rounded nose of each moving surface nests in a cove in the rear spar. At neutral it continues the wing skin. The default is automatic mixing. Connected wing grids use the pilot’s rotation commands and the shared center of mass. Select Roll on the left and right wings to isolate the ailerons. They should move in opposite directions when rolling, once extension has stopped. The controls use the moment arm relative to the center of mass to determine the sign of the deflection. The panel also offers pitch, roll, yaw, neutral and 12° or 25° landing flaps. Pilot input still adjusts the surfaces around the selected flap angle. Neutral holds them flush. For manual braking deploy the parachute from the cockpit toolbar after landing.

[View the glider housing closed and partly deployed](docs/wing-case.png).

[View the straight wing in neutral and with 25° flaps](docs/control-surface.png).

## Symmetry and size

Use **R** to switch between Small, Medium and Large. The previous Medium wings now display Small. The previous Large wings now display Medium. Both retain their geometry and block IDs. The original smallest wings, including the shortest glider cases, have been removed. Replace them before loading older builds with this release. Gear housings retain their dimensions. Parachutes now have a Medium size.

| Dimensions in metres | Small | Medium | Large |
| --- | ---: | ---: | ---: |
| Fixed wing span × chord | 1 × 1 | 2.5 × 2 | 5 × 4 |
| Stabilizer span × chord | 1 × 1 | 2 × 1 | 4 × 2 |
| Glider case length | 1.5 | 2.5 | 4 |
| Telescoping sections | 8 | 12 | 20 |

When placing individual blocks on an existing grid, an odd number of reflections swaps clipped, swept and telescoping wings and angled gear between left and right. Two reflections restore the original hand. The two sides keep the same forward direction across the fuselage. For pasted blueprints or projected grids, set the left and right parts explicitly. Check clearance on both sides before deployment.

## Wheels

Enable **Steering on** at the nose and leave the main gear straight. Maximum steering falls from 55° at taxi speed as speed rises. Small gear uses one wheel, Medium uses two and Large uses a four-wheel bogie.

| Gear | Small | Medium | Large |
| --- | --- | --- | --- |
| Fixed mounting width | 0.5 m | 0.5 m | 1 m |
| Vertical, 45° and side housings | 0.5 × 0.5 × 1 m | 0.5 × 0.5 × 1.5 m | 1 × 1 × 3 m |
| Maximum pivot-to-axle length | 1.33 m | 2 m | 4 m |
| Shock travel | 60 mm | 90 mm | 180 mm |

The 45° gear uses the same tires and axle spacing as the matching side gear. For stowage the wheels rotate parallel to the flat doors and line up along the triangular bay. Both the 45° and side mechanisms deploy 30° out from vertical. Check wheel height and lateral clearance when mixing mechanisms or loading older ships.

Set **Deployed length** in the block control panel. The slider shows pivot-to-axle length along the leg before suspension compression. At 0% the leg is down at its shortest reach. At 100% it uses all three telescoping tubes for the maximum shown above. Mixed sizes share a percentage and show the resulting length range. A stowed leg remembers your setting for the next deployment. A loaded wheel waits for you to unload and command it again.

On **Vertical landing gear**, set **Forward angle** from −180° to +180° in 1° steps. Zero follows the block's forward direction. Viewed from above the wheels, +90° turns right and −90° turns left. The wheels hold this direction with steering off. With steering on, pilot input turns the wheels around the chosen direction. Select several vertical gears to set them together or use **Reset to 0°** to restore their original alignment. The wheels return to the bay alignment before folding and turn back to the saved angle after deployment.

**Lower gear** swings the wheels down and then extends the strut. **Raise gear** shortens it before folding the leg and closing the doors. Fixed gear stays down and has **Extend strut** and **Shorten strut** in the control panel. **Stop** holds an intermediate setting. A parked ship keeps its previous wheel height on load. Unload the wheels before increasing reach. Previously stowed gear retains its percentage and can extend farther on its next deployment.

Keep the entire door sweep and wheel arc clear. **Lower gear**, **Stop**, **Raise gear** and **Toggle brake** are on the cockpit toolbar. Steering centers before motion. Reverse input also brakes.

Each tire sweeps a rounded tread over the runway and samples ground velocity, braking and grip separately. The suspension checks one tick ahead during touchdown and rollout. Only current contact creates support. A recessed rigid hub leaves space for compression, and a progressive spring stiffens near the end of travel. Hard bottoming, striking obstacles and hitting the runway with a door or strut can still cause damage. The braces and pivots follow a calculated path with moving colliders. Suspension forces act on the parent grid. This does not simulate individual joint failure, tire deformation or hydraulic pressure.

The mechanism draws on [Airbus landing gear illustrations](https://www.aircraft.airbus.com/sites/default/files/2025-12/AC_A330-700L_20251201.pdf#page=56), the [NTSB main gear structural description](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=pdf&FileName=DCA24FA120+Structures+Group+Factual-Rel.pdf&ID=17743203#page=4) and the [FAA airframe handbook](https://www.faa.gov/documentlibrary/media/advisory_circular/ac_65-15a.pdf#page=359).

The former nose and main gear share one model per size and deployment type. Previously placed nose gear starts with steering on. New gear defaults to steering off.

This revision removes the standalone flap blocks and the old stock suspension copies. Back up older worlds that contain those prototypes before loading them with this version.

## Parachutes

Mount the yellow double hatch facing clear air. All three housings have a centered 0.5 m conveyor on the underside and each of the four sides. The Medium housing is 0.5 m wide, 1.5 m long and 0.5 m high. Allow 0.25 m more room at each end when replacing the old square Medium housing. Use **R** to select a size.

| Size | Canopy diameter | Full inflation | Construction components | Suggested mass per chute at full strength |
| --- | --- | --- | --- | --- |
| Small | 8 m | 1.3 s | 4 | 160 t |
| Medium | 11 m | 1.65 s | 8 | 300 t |
| Large | 14 m | 2 s | 12 | 500 t |

Manual and automatic deployments always use the full drag curve as the canopy inflates. Drag scales with canopy area and the square of airspeed. For runway braking, deploy a symmetric pair after touchdown. In still air at 0.83 kg/m³, two Small, Medium or Large canopies slow a 146.5 t ship from 300 to 72 km/h in about 52, 50 or 49 m respectively. These estimates exclude wheel braking, wing drag and reverse thrust.

For emergency descent, start with **one Large per 500 tonnes**, rounding up the loaded mass of all connected grids. Balance the hatches around the center of mass. At 0.83 kg/m³ with no wind, one Large per 500 t gives about 9.2 m/s at 1 g and 13 m/s at 2 g. A centered Large on a 293 t ship gives about 7.0 m/s at 1 g. Use extra canopies for thinner air or a gentler landing. A speed below 20 m/s can still damage the ship.

**Auto off** is the default. Select a height from 50 to 5,000 m. Each hatch arms once it measures clearance **above** the setting and fires on descent at or below that height in moving air. It checks terrain and external landing decks under the hatch, ignoring attached grids. The planet surface estimate can miss terrain edits. **Deploy** on the toolbar or in the terminal fires immediately if the hatch is powered, packed and clear, including after a cut below the selected height. Manual launch needs no ground reading, speed or atmosphere. Drag still needs airflow.

For a 300 m/s vertical dive start at 1,000 m or higher in dense air. The 2 g test used about 607 m to slow below 20 m/s at the rated mass. Thin air, wind, rotation, obstacles and late deployment can increase the risk.

In Survival the hatch pulls supplies through any of its five conveyors from reachable inventories on its own grid, excluding other flight equipment. World or personal Creative mode provides unlimited packs, even with an empty inventory.

Select a hatch in the terminal for supply, arming height, ground clearance and deployment issues. A covered hatch reports the obstruction before deployment. To drive status lights, select a parachute in an Event Controller using one of the following stock conditions.

| Condition | Parachute signal |
| --- | --- |
| Weapon Ammo above 50% | A pack is available in the closed hatch. Reads 100% or 0%. |
| Sensor Active | The hatch is packed, armed by altitude and has no known fault. |
| Door Opened | The chute is deploying or open. |

For a green ready light, set **Sensor Active** to turn the light on for True and off for False. Deployment clears the ready signal. Cutting and repacking restores the pack signal once supplies are available, including immediately in Creative.

The chute bursts straight out of the yellow door, then trails into the airflow as it fills. Only a block on the same grid in the first 0.25 m layer directly over the door obstructs launch. A covered hatch keeps its supplies. Nearby wings and armor can visually intersect the fabric without cutting the chute away.

**Cut & repack** keeps the selected height and clears arming. The hatch must measure clearance above the setting again before the next automatic deployment. Only **Off** clears the height. The chute also releases after the grid remains near rest for two seconds.

## Verification

Run from this directory in PowerShell with SE2 installed. Set the paths to your Steam library.

```powershell
$game = 'C:/Games/Steam/steamapps/common/SpaceEngineers2/Game2'
$sdk = 'C:/Games/Steam/steamapps/common/Space Engineers 2 - Mod SDK'
python models/definitions.py "$sdk/GameData"
blender --background --factory-startup --python-exit-code 1 --python models/wings.py
./Build-Mod.ps1 -SdkRoot $sdk
$build = Get-ChildItem bin/build-* -Directory | Sort-Object LastWriteTime -Descending | Select-Object -First 1
python tests/content.py "$($build.FullName)/HaxWings"
dotnet build Plugin/HaxWings.csproj -p:Game2Dir=$game
dotnet run --project tests/aero/aero.csproj -p:Game2Dir=$game
dotnet run --project tests/compat-host/compat-host.csproj -- (Resolve-Path Plugin/bin/Debug/HaxWings.dll).Path $game
```

The offline checks cannot establish in-game flight stability or contact behavior. Test a blocked extension, a loaded wheel, a crosswind landing, a partially extended save and reload, and Survival resupply before relying on a design.


## Control panel groups

Select landing gear together to set length, steering and brakes. Select fixed and telescoping wings together to assign a control surface mode. Telescoping wings, retractable gear and solar arrays share Deploy, Pause and Stow. Chutes have a separate automatic deployment height. Mixed means the selected blocks have different settings. Choose a value to apply it to the group.
