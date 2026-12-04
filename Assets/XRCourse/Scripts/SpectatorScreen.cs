using UnityEngine;

namespace XRCourse
{
    /// <summary>
    /// Renders a non-XR camera into a RenderTexture shown on a screen in the room, so you can see
    /// your own avatar (useful for recording the Exercise 2 video).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class SpectatorScreen : MonoBehaviour
    {
        public Renderer screen;
        public Vector2Int resolution = new Vector2Int(1024, 640);
        public Transform lookAt;

        RenderTexture rt;

        void OnEnable()
        {
            var cam = GetComponent<Camera>();
            rt = new RenderTexture(resolution.x, resolution.y, 24) { name = "SpectatorRT" };
            cam.targetTexture = rt;
            if (screen != null)
            {
                var mat = screen.material;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", rt);
                mat.mainTexture = rt;
            }
        }

        void LateUpdate()
        {
            if (lookAt != null)
                transform.LookAt(lookAt.position + Vector3.up * 0.2f);
        }

        void OnDisable()
        {
            var cam = GetComponent<Camera>();
            cam.targetTexture = null;
            if (rt != null) { rt.Release(); Destroy(rt); }
        }
    }
}
