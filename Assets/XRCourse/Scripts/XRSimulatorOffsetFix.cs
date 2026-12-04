using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace XRCourse
{
    /// <summary>
    /// Works around an XR Interaction Toolkit 3.7 issue: when AR Foundation is installed, the XR Interaction
    /// Simulator's OnSceneLoaded calls RestoreXRSimulationOffsets() even though it never applied any, which
    /// zeroes the XR Origin's Camera Y Offset and moves the Camera Offset object to world (0,0,0). The camera
    /// then ends up on the floor at the world origin. This restores the values the rig had in Awake.
    /// Harmless on device / with a real headset (nothing changes there).
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [RequireComponent(typeof(XROrigin))]
    public class XRSimulatorOffsetFix : MonoBehaviour
    {
        XROrigin origin;
        float cameraYOffset;
        Vector3 offsetLocalPosition;

        void Awake()
        {
            origin = GetComponent<XROrigin>();
            cameraYOffset = origin.CameraYOffset;
            if (origin.CameraFloorOffsetObject != null)
                offsetLocalPosition = origin.CameraFloorOffsetObject.transform.localPosition;
        }

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void Start() => Restore();

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => StartCoroutine(RestoreNextFrame());

        IEnumerator RestoreNextFrame()
        {
            yield return null;
            Restore();
        }

        void Restore()
        {
            if (origin == null) return;

            var offsetObject = origin.CameraFloorOffsetObject;
            if (offsetObject != null)
            {
                var local = offsetObject.transform.localPosition;
                // Only the horizontal part was clobbered; the height is driven by CameraYOffset / tracking mode.
                if (!Mathf.Approximately(local.x, offsetLocalPosition.x) || !Mathf.Approximately(local.z, offsetLocalPosition.z))
                    offsetObject.transform.localPosition = new Vector3(offsetLocalPosition.x, local.y, offsetLocalPosition.z);
            }

            if (Mathf.Approximately(origin.CameraYOffset, 0f) && !Mathf.Approximately(cameraYOffset, 0f))
                origin.CameraYOffset = cameraYOffset;

            // Simulator only (no headset runtime): XROrigin never applies the Camera Y Offset because there is
            // no XRInputSubsystem to report a tracking origin mode, so the camera would sit on the floor.
            if (offsetObject != null && !AnyInputSubsystemRunning())
            {
                var local = offsetObject.transform.localPosition;
                offsetObject.transform.localPosition = new Vector3(local.x, origin.CameraYOffset, local.z);
            }
        }

        static readonly System.Collections.Generic.List<UnityEngine.XR.XRInputSubsystem> s_Subsystems =
            new System.Collections.Generic.List<UnityEngine.XR.XRInputSubsystem>();

        static bool AnyInputSubsystemRunning()
        {
            SubsystemManager.GetSubsystems(s_Subsystems);
            foreach (var s in s_Subsystems)
                if (s.running) return true;
            return false;
        }
    }
}
