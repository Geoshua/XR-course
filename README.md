# XR Course project (Practice Exercises 1–3)

Unity **6000.4.11f1**, URP, OpenXR. The packages are in `Packages/manifest.json`:
XR Interaction Toolkit 3.7.0, OpenXR 1.19.0, XR Plug-in Management 4.6.1, XR Hands 1.10.0.

## One-time setup (in the Unity editor, in this order)

1. **XR Course → 1. Import XR Interaction Toolkit Samples**
   Imports *Starter Assets* (XR Origin rig with move/turn/teleport, ray/poke/grab interactors)
   and the *XR Interaction / Device Simulator*. Wait for compilation to finish.
   If Unity asks to enable the new Input System backend and restart, click **Yes**.
2. **XR Course → 2. Configure OpenXR (Windows + Android)**
   Turns on the OpenXR loader for Windows and Android and enables the Oculus/Meta Touch
   controller profiles and the Meta Quest feature. Then go to
   *Project Settings → XR Plug-in Management → Project Validation* and click **Fix All** on both the
   Windows and Android tabs. If a checkbox didn't get ticked, tick **OpenXR** yourself on each tab.
3. **XR Course → 3. Build Course Scene (Exercises 1-3)**
   Creates and saves `Assets/Scenes/XRCourseRoom.unity` and adds it to Build Settings.

## What the scene contains

| Exercise | Implementation |
|---|---|
| 1.1 Project setup | 6 × 7 m room with windows on the north and west walls, ceiling light, table, shelf |
| 1.2 Locomotion & grabbing | Starter Assets XR Origin (continuous move, snap turn, teleport); the floor is a `TeleportationArea`; five `XRGrabInteractable` objects with physics |
| 2 Avatar & IK | `Avatar`: a robot with a code-built skeleton and a **Humanoid** animation avatar (`Assets/XRCourse/Generated/RobotAvatar.asset`), an Animator controller with an **IK Pass** layer, and `AvatarIKController` (head look-at, hand IK from controllers, body follows the HMD on walk/teleport, scales to your height). A spectator screen on the north wall shows your avatar. |
| 3 XR UI | World-space calculator on the east wall (`Calculator.cs`: 0–9, `.`, + − × ÷, =, C) using `TrackedDeviceGraphicRaycaster` and `XRUIInputModule`, so rays and poke both work. A **CALC** button on the avatar's left palm shows/hides it. |

Scripts: `Assets/XRCourse/Scripts/` (runtime), `Assets/XRCourse/Editor/XRCourseSetup.cs` (scene builder).
Running step 3 again rebuilds the scene from scratch, so put any manual changes in a separate scene,
or stop using the builder once you start customising.

## Testing

- **Simulator:** press Play. The XR Interaction Simulator / Device Simulator is in the scene
  (see its on-screen key help to move the head and controllers).
- **Quest Link:** turn on Link in the headset, keep the build target on Windows, press Play.
- **Quest build:** *File → Build Profiles → Android → Switch Platform*, run Project Validation
  **Fix All** again, connect the headset (developer mode on), then **Build And Run**.

## Swapping in a real avatar (Mixamo / Robot Kyle)

1. Import the `.fbx`, then in *Rig* set **Animation Type = Humanoid** and **Avatar Definition = Create From This Model**.
2. Drag the model into the scene and set its Animator controller to `Generated/AvatarIK.controller`.
3. Add `AvatarIKController` and assign the head (Main Camera), the left/right controllers, and the
   floor reference (XR Origin). Tweak the hand euler offsets if the wrists look rotated.
4. Move the **Palm Menu Anchor** (under the robot's `LeftHand` bone) onto the new model's left-hand bone and delete the robot.

## Known limits

- The robot skeleton has no fingers or toes, and the legs stay in their rest pose (leg IK is an optional extra in Exercise 2).
- The hand rotation offsets assume a T-pose rig. Other models may need a few degrees of tweaking in the inspector.
