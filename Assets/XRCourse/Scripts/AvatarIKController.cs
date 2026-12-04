using System.Collections;
using UnityEngine;

namespace XRCourse
{
    /// <summary>
    /// Exercise 2: drives a humanoid avatar from the HMD and controller poses using Unity's built-in
    /// Animator IK (OnAnimatorIK). The Animator's controller needs a layer with "IK Pass" enabled.
    /// The avatar root follows the headset on the floor plane, so it moves with you when you walk,
    /// use continuous locomotion, or teleport.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class AvatarIKController : MonoBehaviour
    {
        [Header("Tracked targets (Main Camera / Left Controller / Right Controller)")]
        public Transform headTarget;
        public Transform leftHandTarget;
        public Transform rightHandTarget;

        [Tooltip("Transform whose Y is used as the floor height (usually the XR Origin).")]
        public Transform floorReference;

        [Header("IK weights")]
        [Range(0, 1)] public float handPositionWeight = 1f;
        [Range(0, 1)] public float handRotationWeight = 1f;
        [Range(0, 1)] public float lookAtWeight = 1f;

        [Header("Hand offsets (controller space)")]
        [Tooltip("Wrist position relative to the controller grip pose.")]
        public Vector3 handPositionOffset = new Vector3(0f, -0.02f, -0.08f);
        [Tooltip("Extra rotation applied on top of the default T-pose → controller mapping.")]
        public Vector3 leftHandEulerOffset;
        public Vector3 rightHandEulerOffset;

        [Header("Body following")]
        [Tooltip("How far the head bone sits behind the eyes (camera), in metres.")]
        public float eyeForwardOffset = 0.08f;
        [Tooltip("Body yaw starts turning once the head is rotated further than this (degrees).")]
        public float bodyTurnThreshold = 30f;
        public float bodyTurnSpeed = 6f;

        [Header("Height")]
        public bool scaleToUserHeight = true;

        [Header("Legs")]
        [Tooltip("Keep the feet planted on the floor with foot IK (knees bend when you crouch).")]
        public bool plantFeet = true;

        Animator animator;
        Vector3 headOffsetInRoot;   // head bone position relative to root, in unscaled root space
        float avatarEyeHeight;
        float hipsRestHeight;       // unscaled
        Vector3 leftFootRest, rightFootRest; // unscaled, root space
        float targetYaw;

        // Maps the T-pose hand frame (fingers along ∓X, palm down) to the controller frame
        // (fingers along +Z, palm facing inward).
        static readonly Quaternion LeftTPoseToController = Quaternion.LookRotation(Vector3.up, Vector3.left);
        static readonly Quaternion RightTPoseToController = Quaternion.LookRotation(Vector3.up, Vector3.right);

        void Awake()
        {
            animator = GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
            {
                headOffsetInRoot = transform.InverseTransformPoint(head.position);
                avatarEyeHeight = headOffsetInRoot.y + 0.08f;
            }
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips != null) hipsRestHeight = transform.InverseTransformPoint(hips.position).y;
            var lf = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rf = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (lf != null) leftFootRest = transform.InverseTransformPoint(lf.position);
            if (rf != null) rightFootRest = transform.InverseTransformPoint(rf.position);
            targetYaw = transform.eulerAngles.y;
        }

        IEnumerator Start()
        {
            if (!scaleToUserHeight || headTarget == null)
                yield break;

            // Wait until tracking has delivered a plausible head height.
            yield return new WaitForSeconds(1f);
            ScaleToUserHeight();
        }

        /// <summary>Scales the avatar so its eye height matches the current headset height.</summary>
        [ContextMenu("Scale To User Height")]
        public void ScaleToUserHeight()
        {
            if (headTarget == null || avatarEyeHeight <= 0f) return;
            float floorY = floorReference != null ? floorReference.position.y : 0f;
            float userEye = headTarget.position.y - floorY;
            if (userEye < 0.8f) return; // seated / not tracking yet
            transform.localScale = Vector3.one * (userEye / avatarEyeHeight);
        }

        void LateUpdate()
        {
            // Root following runs after locomotion has moved the rig this frame.
            FollowHead();
        }

        void FollowHead()
        {
            if (headTarget == null) return;

            Vector3 headForward = Vector3.ProjectOnPlane(headTarget.forward, Vector3.up);
            if (headForward.sqrMagnitude < 1e-4f)
                headForward = Vector3.ProjectOnPlane(headTarget.up, Vector3.up);
            float headYaw = Quaternion.LookRotation(headForward.normalized, Vector3.up).eulerAngles.y;

            // Turn the body only once the head is turned far enough, like real people do.
            float delta = Mathf.DeltaAngle(targetYaw, headYaw);
            if (Mathf.Abs(delta) > bodyTurnThreshold)
                targetYaw = headYaw - Mathf.Sign(delta) * bodyTurnThreshold * 0.5f;

            float yaw = Mathf.LerpAngle(transform.eulerAngles.y, targetYaw, 1f - Mathf.Exp(-bodyTurnSpeed * Time.deltaTime));
            Quaternion rootRotation = Quaternion.Euler(0f, yaw, 0f);

            float scale = transform.localScale.y;
            Vector3 headBoneWorldOffset = rootRotation * new Vector3(headOffsetInRoot.x, 0f, headOffsetInRoot.z) * scale;
            Vector3 eyeToHead = -headForward.normalized * eyeForwardOffset;
            float floorY = floorReference != null ? floorReference.position.y : transform.position.y;

            Vector3 pos = headTarget.position + eyeToHead - headBoneWorldOffset;
            pos.y = floorY;

            transform.SetPositionAndRotation(pos, rootRotation);
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (animator == null) return;

            // Without an animation clip a Humanoid's body sits at the root (hips on the floor),
            // so place the body explicitly: hips at rest height, lowered when the user crouches.
            float s = transform.localScale.y;
            float floorY = floorReference != null ? floorReference.position.y : transform.position.y;
            float hipsY = hipsRestHeight * s;
            if (headTarget != null)
            {
                float wanted = (headTarget.position.y - floorY) - (avatarEyeHeight - hipsRestHeight) * s;
                hipsY = Mathf.Clamp(wanted, hipsRestHeight * s * 0.45f, hipsRestHeight * s);
            }
            animator.bodyPosition = new Vector3(transform.position.x, floorY + hipsY, transform.position.z);
            animator.bodyRotation = transform.rotation;

            if (plantFeet)
            {
                PlantFoot(AvatarIKGoal.LeftFoot, leftFootRest, floorY);
                PlantFoot(AvatarIKGoal.RightFoot, rightFootRest, floorY);
            }

            if (headTarget != null)
            {
                animator.SetLookAtWeight(lookAtWeight, 0.2f, 1f, 1f, 0.5f);
                animator.SetLookAtPosition(headTarget.position + headTarget.forward * 2f);
            }

            ApplyHand(AvatarIKGoal.LeftHand, leftHandTarget, LeftTPoseToController * Quaternion.Euler(leftHandEulerOffset));
            ApplyHand(AvatarIKGoal.RightHand, rightHandTarget, RightTPoseToController * Quaternion.Euler(rightHandEulerOffset));
        }

        void PlantFoot(AvatarIKGoal goal, Vector3 restLocal, float floorY)
        {
            Vector3 p = transform.TransformPoint(restLocal);
            p.y = floorY + restLocal.y * transform.localScale.y;
            animator.SetIKPositionWeight(goal, 1f);
            animator.SetIKRotationWeight(goal, 1f);
            animator.SetIKPosition(goal, p);
            animator.SetIKRotation(goal, transform.rotation);
        }

        void ApplyHand(AvatarIKGoal goal, Transform target, Quaternion rotationOffset)
        {
            if (target == null || !target.gameObject.activeInHierarchy)
            {
                animator.SetIKPositionWeight(goal, 0f);
                animator.SetIKRotationWeight(goal, 0f);
                return;
            }

            animator.SetIKPositionWeight(goal, handPositionWeight);
            animator.SetIKRotationWeight(goal, handRotationWeight);
            animator.SetIKPosition(goal, target.TransformPoint(handPositionOffset));
            animator.SetIKRotation(goal, target.rotation * rotationOffset);
        }
    }
}
