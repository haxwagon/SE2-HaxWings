# HaxWings

Single-player flight test for Space Engineers 2 4.1.1.97. This requires the SDK block project and the matching gameplay plugin. The local Shipyard launcher includes both in **Shipyard with mods - Copy**.

## First airplane

1. Test in atmosphere. Search **HaxWings** in G, choose a group, and use **R** for size. Point fixed wing chevrons toward the nose. On deployable wings the arrow points outboard. Fit identical left and right panels with their lifting faces up.
2. Start with straight panels near the center of mass. Put stabilizers behind it. The hinged trailing edge of a vertical stabilizer can act as a rudder. Use a gyro as a backup while tuning.
3. Use a nose wheel forward of the center of mass and a wide pair of main wheels just behind it. Start with the same gear size and mechanism on all three. Check that the fuselage clears the ground and that the deployed wheels share a ground plane.
4. Use the ship’s normal thruster controls. Disable inertial dampeners for the glide test. Automatic deflects the control surfaces in response to your pitch, roll and yaw inputs. Neutral holds them flush. Deployable wings respond at full extension.
5. Start with a straight taxi and brake test. Increase airspeed before pitching up gently. At height, reduce thrust, compare a shallow glide with a steeper descent, and watch for a stall at excessive pitch. Lower the gear early enough to verify every unit is down.

## What to build

| G group | Choices | Use |
| --- | --- | --- |
| Atmospheric wings | Straight, clipped left/right, swept left/right, stabilizer | Integrated elevators, rudders or ailerons. Stabilizers have a symmetric airfoil. |
| Deployable wings | Straight left/right and swept left/right | Stowed width 0.5 m. No lift until exposed. Integrated flaps activate at full extension. |
| Parachutes | Parachute hatch | Manual drag braking or automatic altitude trigger |
| Landing gear | Fixed, straight down, 45° left/right and side left/right | Enable steering on any gear. Wheels roll freely. |

Use **Extend pair** or **Retract pair** to command every matching deployable wing of that type and size on the same grid. Individual blocks can stop if obstructed. Check both sides before flying. Lift and drag use the exposed panel area, local airflow, atmospheric density, wind and angular velocity. Each panel applies force at its own quarter chord. Air pressure, wing flexibility and fuselage airflow are approximations.

Mount the case on any of its five faces without a yellow door seam. Gliders stow in a 0.5 × 0.5 m case. Small, Medium and Large cases are 1, 1.5 and 2.5 m long. Leave 1.71, 3.41 or 5.12 m clear on the deployment side, respectively. The yellow seam marks two hinged doors. They open before any panels slide out. The trailing edges center before the panels slide back inside and the doors close. If blocked, clear the obstruction and command the wing again.

Every wing has its own control surface. The rounded nose of each moving surface nests in a cove in the rear spar. At neutral it continues the wing skin. The default is automatic mixing. The controls use the moment arm relative to the center of mass to determine the sign of the deflection. The panel also offers pitch, roll, yaw, neutral and 12° or 25° landing flaps. Pilot input still adjusts the surfaces around the selected flap angle. Neutral holds them flush. For manual braking deploy the parachute from the cockpit toolbar after landing.

[View the glider housing closed and partly deployed](docs/wing-case.png).

[View the straight wing in neutral and with 25° flaps](docs/control-surface.png).

## Symmetry and size

Use **R** to switch between Small, Medium and Large. Previously placed small wings and gear retain their block IDs and now display Medium. Small fixed wings measure 0.5 × 0.5 m. Parachutes still have two sizes.

When placing individual blocks on an existing grid, an odd number of reflections swaps clipped, swept and deployable wings and angled gear between left and right. Two reflections restore the original hand. The two sides keep the same forward direction across the fuselage. For pasted blueprints or projected grids, set the left and right parts explicitly. Check clearance on both sides before deployment.

## Wheels

Enable **Steering on** at the nose and leave the main gear straight. Maximum steering falls from 55° at taxi speed as speed rises. Small gear uses one wheel, Medium uses two and Large uses a four-wheel bogie.

| Gear | Small | Medium | Large |
| --- | --- | --- | --- |
| Fixed mounting width | 0.5 m | 0.5 m | 1 m |
| Vertical, 45° and side housings | 0.5 × 0.5 × 1 m | 0.5 × 0.5 × 1.5 m | 1 × 1 × 3 m |
| Shock travel | 60 mm | 90 mm | 180 mm |

The 45° cases occupy a triangular section inside those dimensions and use smaller wheels to clear the sloped doors. Both the 45° and side mechanisms deploy 30° out from vertical. Check wheel height and lateral clearance when mixing mechanisms or loading older ships.

All struts telescope an extra 0.25 m on Small, 0.375 m on Medium and 0.75 m on Large along the leg. Set **Deployed length** in the block control panel. The slider shows pivot-to-axle length before suspension compression. At 0% the leg is down at its shortest reach. At 100% it uses all available travel. Mixed sizes share a percentage and show the resulting length range. A stowed leg remembers your setting for the next deployment. A loaded wheel waits for you to unload and command it again.

**Lower gear** swings the wheels down and then extends the strut. **Raise gear** shortens it before folding the leg and closing the doors. Fixed gear stays down and has **Extend strut** and **Shorten strut** in the control panel. **Stop** holds an intermediate setting. Unload the wheels before changing reach. Previously deployed gear loads at short reach so you can extend it once airborne.

Keep the entire door sweep and wheel arc clear. **Lower gear**, **Stop**, **Raise gear** and **Toggle brake** are on the cockpit toolbar. Steering centers before motion. Reverse input also brakes.

Each tire samples ground velocity, braking and grip separately. The braces and pivots follow a calculated path with moving colliders. Suspension forces act on the parent grid. This does not simulate individual joint failure, tire deformation or hydraulic pressure.

The mechanism draws on [Airbus landing gear illustrations](https://www.aircraft.airbus.com/sites/default/files/2025-12/AC_A330-700L_20251201.pdf#page=56), the [NTSB main gear structural description](https://data.ntsb.gov/Docket/Document/docBLOB?FileExtension=pdf&FileName=DCA24FA120+Structures+Group+Factual-Rel.pdf&ID=17743203#page=4) and the [FAA airframe handbook](https://www.faa.gov/documentlibrary/media/advisory_circular/ac_65-15a.pdf#page=359).

The former nose and main gear share one model per size and deployment type. Previously placed nose gear starts with steering on. New gear defaults to steering off.

This revision removes the standalone flap blocks and the old stock suspension copies. Back up older worlds that contain those prototypes before loading them with this version.

## Parachutes

Mount the yellow double hatch facing clear air, with the small conveyor underneath. The small chute has an 8 m canopy and the large a 14 m canopy. In Survival each deployment uses 4 or 12 construction components respectively. The hatch pulls replacements from reachable inventories on its own grid, excluding other flight equipment. Creative skips component costs.

**Auto off** is the default. Choose a height from 50 to 5,000 m for automatic deployment while descending in air. Height is measured down the gravity vector to the first external collider, which can include a landing deck. **Deploy** also works manually with the automatic setting off or on. There is no runway mode. Allow space for the canopy to trail behind the aircraft. Full inflation takes approximately 1.3 or 2 seconds. A single chute may be inadequate for a heavy ship.

A blocked clearance check cancels deployment before consuming supplies. The fabric uses sampled lines and a rim and crown clearance check. It can snag and cut away. This is an approximation of cloth contact, so thin obstacles and fast impacts may be missed. **Cut & repack** disarms automatic deployment. The chute also releases after the grid remains near rest for two seconds.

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

Select landing gear together to set length, steering and brakes. Select fixed and deployable wings together to assign a control surface mode. Deployable wings, retractable gear and solar arrays share Deploy, Pause and Stow. Chutes have a separate automatic deployment height. Mixed means the selected blocks have different settings. Choose a value to apply it to the group.
