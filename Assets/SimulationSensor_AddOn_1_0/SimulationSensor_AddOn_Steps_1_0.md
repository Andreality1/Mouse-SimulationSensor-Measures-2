# Simulation Sensor add-on 1_0: connecting 3D GameObjects to a simulation

These steps connect everything we built on top of the path tracer to **any** Main script + compute shader pair
that does not have it yet (for example a copy of `Main_SimulationSensor_21_0.cs` + `Compu_SimulationSensor_16_0_to_21_0.compute`):

- 3D GameObjects shown in the traced main view, placed by the camera depth buffer, drawn exactly as Unity draws them;
- number panels, rulers and Measurement T's that read the simulation's sizes;
- no trail behind objects that move.

Do **not** apply these steps to `Main_SimulationSensor_22_0` / `Compu_SimulationSensor_16_0_to_22_0`: those two already
have all of this written into them (the same names would be declared twice).

## The add-on files (they never change, every version uses them)

| File | Side | What it is |
|---|---|---|
| `SimulationSensor_DepthMix_1_0.hlsl` | compute | The depth-buffer mix: read the depth per pixel, decide "GameObject or traced scene". |
| `SimulationSensor_DepthMix_1_0.cs` | C# | Gives the compute shader the camera image and depth buffer (`Bind`), one call per frame. |
| `SimulationSensor_LinkTemplate_1_0.txt` | C# | Members to paste into the Main script so panels, rulers and T's can read its sizes. |
| `SimulationSensor_Link_1_0.cs` | C# | The shared link (interface, list of sizes). Already in the project. |

Objects that use the link (already in the project, nothing to change): `NumberPanel_SimulationSensor_1_0`,
`MeasureT_SimulationSensor_1_0`, `Ruler_SimulationSensor_1_0`, `SimulationSensor_Object_1_0`, `ScreenText_SimulationSensor_1_0`.

---

## Part A: the Main script (C#), 5 steps

**A1. Class line** (only needed for panels, rulers, T's and the Distances text): add the link.

```csharp
public class Main_SimulationSensor_XX_0 : MonoBehaviour, ISimulationSensor_1_0
```

**A2. Fields**: add these two next to the other private fields.

```csharp
private bool _depthMixActive;            // true while GameObjects are mixed into the traced view
private int _sceneObjectsVersion = -1;   // to restart the average when GameObjects / panels / T's move
```

**A3. Link members**: open `SimulationSensor_LinkTemplate_1_0.txt` and paste everything below its line of dashes
inside the class (for example just above `Start()`).

**A4. In `Start()`**, after `_camera = GetComponent<Camera>();`:

```csharp
SimulationSensor_DepthMix_1_0.Prepare(_camera);   // depth buffer on, Near Clip 0.001
```

**A5. In `OnRenderImage`**, two lines.

Next to the other resets, before `_currentSample++;`:

```csharp
if (SimulationSensor_DepthMix_1_0.SceneObjectsChanged(ref _sceneObjectsVersion)) _currentSample = 0;
```

Just before `hybridShader.Dispatch(kernelMain, ...)`:

```csharp
_depthMixActive = SimulationSensor_DepthMix_1_0.Bind(hybridShader, kernelMain, _camera, source);
```

---

## Part B: the compute shader, 6 steps

All of these go in the main-view kernel (`CSMain`). The sensor kernels are not touched.

**B1. Include**: after the `struct Ray` / `struct HitRecord` definitions:

```hlsl
#include "Assets/SimulationSensor_AddOn_1_0/SimulationSensor_DepthMix_1_0.hlsl"
```

(The path is from the project's Assets folder. If you rename or move the add-on folder, change it here too.)

(If material ID 20 is already used, put `#define DEPTHMIX_MATERIAL 21` (any free number) on the line above it.)

**B2. Once per pixel**: in `CSMain`, after `jitterRay` is made and before the sample loop:

```hlsl
DepthMixPixel depthMix = DepthMix_ReadPixel(id.xy, jitterRay.direction);
```

**B3. Once per sample**: at the start of the sample loop body, next to `bool viaOptics = false;`:

```hlsl
DepthMixRay dmRay = DepthMix_NewRay();
```

**B4. After all the intersection tests of a bounce**: after the `if (i == 0) { ... } else if (viaOptics ...) { ... }`
blocks, just before `if (hit.didIntersect) {`:

```hlsl
float objT;
if ((i == 0 || viaOptics) && DepthMix_Nearer(depthMix, dmRay, hit.t, objT)) {
    hit.didIntersect = true;
    hit.t = objT;
    hit.position = ray.origin + objT * ray.direction;
    hit.normal = -ray.direction;
    hit.materialID = DEPTHMIX_MATERIAL;
}
```

(`hit.t` starts at 1e20 when nothing was hit, so this also works for "no traced hit".)

**B5. Its color**: the first test inside `if (hit.didIntersect) {`:

```hlsl
if (hit.materialID == DEPTHMIX_MATERIAL) {
    accumulatedFrameRGB += depthMix.rgb * throughput;   // exactly as Unity drew it
    sampleHitSkyDirectly = false;
    break;
}
```

**B6. Keep track of the straight camera ray** (the depth buffer only applies there):

- where the ray goes **through** the see-through sensor plane (material 10, before `ray.origin = ...`):
  ```hlsl
  DepthMix_Straight(dmRay, hit.t + T_EPS);
  ```
- where the ray **bends**, in the lens (material 12, next to `viaOptics = true;`) and in the diffuse bounce
  (material 2, after `ray.direction = targetDir;`):
  ```hlsl
  DepthMix_Bent(dmRay);
  ```

---

## Check

1. Unity compiles with no red errors.
2. Right-click in the Hierarchy, then **Simulation Sensor > Cube**, and press Play: the cube is in the traced view,
   hidden only where the lens, housing or paper is in front of it.
3. The cube's **Status** line (Simulation Sensor Object component) says `OK`.
4. If you did A1/A3: **Simulation Sensor > Measurement T (LED sides)** shows the three LED dimensions.

## What the add-on does not do

- GameObjects are **not** in the sensor image and are not lit by the LED: they are Unity's own drawing, placed by depth.
- Transparent materials write no depth, so they cannot be placed; use opaque ones.
- The depth buffer holds one distance per screen pixel, so GameObjects are not seen through the lens.
