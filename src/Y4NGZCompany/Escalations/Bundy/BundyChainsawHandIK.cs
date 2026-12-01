using System;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Escalations.Bundy.AI;

namespace Y4NGZCompany.Escalations.Bundy;

public class BundyChainsawHandIK : MonoBehaviour
{
    public static bool DiagnosticDisableAllIK = false;

    public Animator animator;
    public Transform rightHandTarget;
    public Transform chainsawProp;
    public bool disableBasicAttackIK = false;
    [Range(0f, 1f)] public float rightHandPositionWeight = 0f;
    [Range(0f, 1f)] public float rightHandRotationWeight = 0f;
    [Range(0f, 1f)] public float basicAttackPositionWeight = 0f;
    [Range(0f, 1f)] public float basicAttackRotationWeight = 0f;
    [Range(0f, 1f)] public float basicAttackPeakPositionWeight = 0.72f;
    [Range(0f, 1f)] public float basicAttackPeakRotationWeight = 0.45f;
    public float basicAttackBlendSeconds = 0.12f;
    public bool stateGatedIK = true;
    [Header("Canonical generic rig")]
    public bool genericTwoBoneGrip = false;
    public bool overrideAnimatedRightHandTarget = false;
    public Vector3 rightHandTargetLocalAnchor = new Vector3(0.0689f, 0.1238f, -0.2321f);

    private const int IkCategoryNone = 0;
    private const int IkCategoryBlocked = 1;
    private const int IkCategoryLocomotion = 2;
    private const int IkCategoryBasicAttack = 3;

    // Measured on the canonical rig at rest (BodyCant probe, 2026-07-16).
    private static readonly Vector3 HeadLocalLookAxis =
        new Vector3(0.02f, -1f, 0f).normalized;

    private bool _warnedMissingSetup;
    private Transform _rightHandBone;
    private Transform _leftHandBone;
    private Transform _rightUpperArmBone;
    private Transform _rightLowerArmBone;
    private Transform _leftUpperArmBone;

    // Generic LateUpdate head-aim state.
    private BundyAIBase _ai;
    private UnityEngine.AI.NavMeshAgent _agent;
    private Transform _neckBone;
    private Transform _headBone;
    private bool _headBonesResolved;
    private Quaternion _smoothedHeadAimLocalCorrection = Quaternion.identity;
    private float _headAimBlend = 1f;
    private const float HeadAimGateSmoothingSeconds = 0.2f;
    // #319: the yaw clamp used to PIN the head at the rail, so a target that walked
    // behind Bundy left him staring sideways, and the signed yaw flipping ±180° at
    // the rear made the pin jump rail-to-rail in one frame ("owl neck"). Fading the
    // correction out over the last 20° before the clamp means the head is already at
    // weight 0 (authored pose) by the time the sign can flip, so the flip is invisible.
    // The band is wide enough to double as the hysteresis against edge flicker.
    private const float HeadAimYawFadeDegrees = 20f;
    private const float HeadAimMovementSpeedThreshold = 0.1f;

    // Frame-count cache for ResolveCurrentIkCategory: the category is queried several times per
    // frame (the LateUpdate offsets and head aim) and GetCurrentAnimatorClipInfo allocates.
    // Same pattern as BundyAIBase.Audio.cs GetBaseLayerClip.
    private int _ikCategoryFrame = -1;
    private int _ikCategoryCached = IkCategoryNone;
    private bool _loggedDisabled;
    private float _basicAttackIkBlend;

    private void Reset()
    {
        animator = GetComponent<Animator>();
    }

    private void Awake()
    {
        if (animator == null)
            animator = GetComponent<Animator>();
        if (rightHandTarget == null)
            rightHandTarget = FindChildRecursive(transform, "BundyChainsaw_RightHandIKTarget");
        ResolveChainsawProp();
        ResolveRightHandBone();
        ResolveLeftHandBone();
        ResolveHeadBones();
    }

    private void ResolveAiAndAgent()
    {
        if (_ai == null)
            _ai = GetComponentInParent<BundyAIBase>();
        if (_agent == null && _ai != null)
            _agent = _ai.GetComponent<UnityEngine.AI.NavMeshAgent>();
    }

    // Manual head steering for the Avatar-less canonical rig. Animator has already
    // sampled this frame's authored pose when LateUpdate runs, so the measured
    // local look axis can be corrected in world space.
    private void ApplyGenericHeadAim()
    {
        ResolveHeadBones();
        if (animator == null || _headBone == null)
            return;

        ResolveAiAndAgent();

        int category = ResolveCurrentIkCategory();
        bool enabled = BundyPlugin.ModConfig?.ChainsawHeadAimEnabled?.Value ?? true;
        bool allowed = enabled && category == IkCategoryLocomotion;
        bool hasTarget = false;
        Vector3 point = Vector3.zero;

        if (allowed)
        {
            if (_ai != null && _ai.TryGetChaseLookAtPoint(out point))
            {
                hasTarget = true;
            }
            else
            {
                Vector3 horizontalVelocity = _agent != null && _agent.enabled
                    ? _agent.velocity
                    : Vector3.zero;
                horizontalVelocity.y = 0f;
                if (horizontalVelocity.sqrMagnitude >=
                    HeadAimMovementSpeedThreshold * HeadAimMovementSpeedThreshold)
                {
                    point = _headBone.position + horizontalVelocity.normalized;
                    hasTarget = true;
                }
            }
        }

        Quaternion authoredHeadRotation = _headBone.rotation;
        Quaternion targetLocalCorrection = Quaternion.identity;
        float appliedYaw = 0f;
        float appliedPitch = 0f;
        float aimWeight = 0f;
        if (allowed && hasTarget)
        {
            Vector3 toTarget = point - _headBone.position;
            if (toTarget.sqrMagnitude > 0.000001f)
            {
                Vector3 desired = toTarget.normalized;
                // #319: the clamp has to be measured against the body the player can
                // SEE, not the AI root. BundyAIBase.ApplyVisualYawCorrection yaws (and
                // rolls) the animator child relative to the root every frame, so a root
                // basis let the head sit up to that yaw off-centre before the clamp even
                // engaged. The animator transform is the one that correction writes to and
                // the whole rendered body hangs off it, so its forward IS the rendered
                // facing. Deliberately NOT the spine chain: this rig's bone axes are
                // non-standard (see HeadLocalLookAxis, measured as -Y) so there is no
                // verified spine forward, and the spine is the head's parent, so its
                // forward would be a moving basis the fade band would chase.
                Transform referenceTransform = animator.transform;
                Vector3 referenceForward = referenceTransform != null
                    ? referenceTransform.forward
                    : Vector3.forward;
                referenceForward.y = 0f;
                if (referenceForward.sqrMagnitude < 0.000001f && _ai != null)
                {
                    referenceForward = _ai.transform.forward;
                    referenceForward.y = 0f;
                }
                if (referenceForward.sqrMagnitude < 0.000001f)
                    referenceForward = Vector3.forward;
                referenceForward.Normalize();

                Vector3 desiredHorizontal = Vector3.ProjectOnPlane(desired, Vector3.up);
                float desiredYaw = desiredHorizontal.sqrMagnitude > 0.000001f
                    ? Vector3.SignedAngle(
                        referenceForward,
                        desiredHorizontal.normalized,
                        Vector3.up)
                    : 0f;
                float desiredPitch = Mathf.Atan2(
                    desired.y,
                    Mathf.Max(desiredHorizontal.magnitude, 0.0001f)) * Mathf.Rad2Deg;

                float yawClamp = Mathf.Clamp(
                    BundyPlugin.ModConfig?.ChainsawHeadAimYawClampDegrees?.Value ?? 60f,
                    0f,
                    120f);
                float pitchClamp = Mathf.Clamp(
                    BundyPlugin.ModConfig?.ChainsawHeadAimPitchClampDegrees?.Value ?? 25f,
                    0f,
                    60f);
                // The clamp still decides the DIRECTION the head is pointed; the weight
                // decides how much of that correction is worth applying. Full strength up
                // to (clamp - fade), linearly out to zero at the clamp itself.
                aimWeight = 1f - Mathf.InverseLerp(
                    yawClamp - HeadAimYawFadeDegrees,
                    yawClamp,
                    Mathf.Abs(desiredYaw));
                float clampedTargetYaw = Mathf.Clamp(desiredYaw, -yawClamp, yawClamp);
                float clampedTargetPitch = Mathf.Clamp(desiredPitch, -pitchClamp, pitchClamp);

                Vector3 clampedDesiredHorizontal =
                    Quaternion.AngleAxis(clampedTargetYaw, Vector3.up) * referenceForward;
                float clampedPitchRadians = clampedTargetPitch * Mathf.Deg2Rad;
                Vector3 clampedDesired = (
                    clampedDesiredHorizontal * Mathf.Cos(clampedPitchRadians) +
                    Vector3.up * Mathf.Sin(clampedPitchRadians)).normalized;

                Vector3 currentLook = authoredHeadRotation * HeadLocalLookAxis;
                currentLook.Normalize();
                Vector3 currentHorizontal = Vector3.ProjectOnPlane(currentLook, Vector3.up);
                Vector3 clampedHorizontal =
                    Vector3.ProjectOnPlane(clampedDesired, Vector3.up);
                if (currentHorizontal.sqrMagnitude > 0.000001f &&
                    clampedHorizontal.sqrMagnitude > 0.000001f)
                {
                    appliedYaw = Vector3.SignedAngle(
                        currentHorizontal.normalized,
                        clampedHorizontal.normalized,
                        Vector3.up);
                }

                Quaternion yawCorrection = Quaternion.AngleAxis(appliedYaw, Vector3.up);
                Vector3 postYawLook = (yawCorrection * currentLook).normalized;
                Vector3 postYawHorizontal =
                    Vector3.ProjectOnPlane(postYawLook, Vector3.up);
                float postYawElevation = Mathf.Atan2(
                    postYawLook.y,
                    Mathf.Max(postYawHorizontal.magnitude, 0.0001f)) * Mathf.Rad2Deg;
                float desiredElevation = Mathf.Atan2(
                    clampedDesired.y,
                    Mathf.Max(clampedHorizontal.magnitude, 0.0001f)) * Mathf.Rad2Deg;
                appliedPitch = desiredElevation - postYawElevation;

                Vector3 postYawRight = postYawHorizontal.sqrMagnitude > 0.000001f
                    ? Vector3.Cross(Vector3.up, postYawHorizontal.normalized)
                    : Vector3.Cross(Vector3.up, referenceForward);
                if (postYawRight.sqrMagnitude < 0.000001f)
                    postYawRight = Vector3.right;
                postYawRight.Normalize();

                // Apply yaw first, then pitch about the post-yaw horizontal right
                // axis. Omitting a twist term keeps the correction roll-free.
                Quaternion targetWorldCorrection =
                    Quaternion.AngleAxis(-appliedPitch, postYawRight) * yawCorrection;
                targetLocalCorrection =
                    Quaternion.Inverse(authoredHeadRotation) *
                    targetWorldCorrection *
                    authoredHeadRotation;
                // Pitch rides the same weight rather than getting its own band: the two
                // axes are already composed into one correction here, and a head still
                // craned up/down at a target it has stopped tracking reads as broken.
                // The existing ChainsawHeadAimSmoothingSeconds slerp below carries the
                // fade in time; this only sets where it is heading.
                targetLocalCorrection = Quaternion.Slerp(
                    Quaternion.identity,
                    targetLocalCorrection,
                    aimWeight);
            }
        }

        float deltaTime = Mathf.Max(0f, Time.deltaTime);
        if (allowed)
        {
            float smoothingSeconds = Mathf.Clamp(
                BundyPlugin.ModConfig?.ChainsawHeadAimSmoothingSeconds?.Value ?? 0.2f,
                0.01f,
                2f);
            _smoothedHeadAimLocalCorrection = Quaternion.Slerp(
                _smoothedHeadAimLocalCorrection,
                targetLocalCorrection,
                DampingAlpha(deltaTime, smoothingSeconds));
        }

        _headAimBlend = Mathf.Lerp(
            _headAimBlend,
            allowed ? 1f : 0f,
            DampingAlpha(deltaTime, HeadAimGateSmoothingSeconds));
        if (_headAimBlend < 0.0001f)
            _headAimBlend = 0f;
        else if (_headAimBlend > 0.9999f)
            _headAimBlend = 1f;

        Quaternion appliedLocalCorrection = Quaternion.Slerp(
            Quaternion.identity,
            _smoothedHeadAimLocalCorrection,
            _headAimBlend);
        Quaternion worldCorrection =
            authoredHeadRotation * appliedLocalCorrection * Quaternion.Inverse(authoredHeadRotation);

        if (_neckBone != null)
        {
            _neckBone.rotation =
                Quaternion.Slerp(Quaternion.identity, worldCorrection, 0.35f) *
                _neckBone.rotation;
            _headBone.rotation =
                Quaternion.Slerp(Quaternion.identity, worldCorrection, 0.65f) *
                _headBone.rotation;
        }
        else
        {
            _headBone.rotation = worldCorrection * _headBone.rotation;
        }
    }

    private static float DampingAlpha(float deltaTime, float timeConstant)
    {
        if (deltaTime <= 0f)
            return 0f;
        return 1f - Mathf.Exp(-deltaTime / Mathf.Max(0.0001f, timeConstant));
    }

    private void ResolveHeadBones()
    {
        if (_headBonesResolved || animator == null)
            return;

        Transform canonicalArmature = FindChildRecursive(animator.transform, "Armature");
        Transform searchRoot = canonicalArmature != null ? canonicalArmature : animator.transform;
        _neckBone = FindChildRecursive(searchRoot, "neck_01");
        _headBone = FindChildRecursive(searchRoot, "head");

        // Preserve compatibility with any old Humanoid test prefab, but the
        // production canonical rig resolves the exact generic names above.
        if (_headBone == null && animator.avatar != null && animator.avatar.isHuman)
            _headBone = animator.GetBoneTransform(HumanBodyBones.Head);
        if (_neckBone == null && animator.avatar != null && animator.avatar.isHuman)
            _neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);

        _headBonesResolved = _headBone != null;
    }

    private void LateUpdate()
    {
        // The canonical generic rig runs entirely through LateUpdate; this gate
        // disables the head aim, the elbows-out offset, the two-bone grip and the
        // target anchor restore.
        if (DiagnosticDisableAllIK)
        {
            if (!_loggedDisabled)
            {
                _loggedDisabled = true;
                LogIkWarning("[BundyIK] EARLY_EXIT: DiagnosticDisableAllIK=true (generic LateUpdate path)");
            }
            return;
        }

        if (animator == null)
            animator = GetComponent<Animator>();
        if (animator == null)
        {
            WarnMissingSetupOnce();
            return;
        }

        // Head aim runs before any hand or prop work.
        ApplyGenericHeadAim();

        if (rightHandTarget == null)
            rightHandTarget = FindChildRecursive(transform, "BundyChainsaw_RightHandIKTarget");
        ResolveChainsawProp();
        RestoreCanonicalTargetAnchor();
        ResolveRightHandBone();
        ResolveLeftHandBone();

        // Locomotion shoulder shaping stays upstream of the grip solver so it
        // can restore the authored hands-on-saw contact after the offset.
        ApplyElbowsOutOffset();

        if (rightHandTarget == null)
        {
            WarnMissingSetupOnce();
            return;
        }

        if (genericTwoBoneGrip)
            ApplyGenericTwoBoneGrip();
        else if (!(BundyPlugin.ModConfig?.ChainsawDisableGenericGripSolver?.Value ?? false))
            WarnMissingSetupOnce();
    }

    private void ResolveRightHandBone()
    {
        if (_rightHandBone != null || animator == null)
            return;

        Transform canonicalArmature = FindChildRecursive(animator.transform, "Armature");
        if (canonicalArmature != null)
            _rightHandBone = FindChildRecursive(canonicalArmature, "hand_r");
        if (_rightHandBone == null && animator.avatar != null && animator.avatar.isHuman)
            _rightHandBone = animator.GetBoneTransform(HumanBodyBones.RightHand);
        if (_rightHandBone == null)
            _rightHandBone = FindChildRecursive(transform, "mixamorig:RightHand");
        if (_rightHandBone == null)
            _rightHandBone = FindChildRecursive(transform, "CC_Base_R_Hand");
    }

    private void ResolveLeftHandBone()
    {
        if (_leftHandBone != null || animator == null)
            return;

        Transform canonicalArmature = FindChildRecursive(animator.transform, "Armature");
        if (canonicalArmature != null)
            _leftHandBone = FindChildRecursive(canonicalArmature, "hand_l");
        if (_leftHandBone == null && animator.avatar != null && animator.avatar.isHuman)
            _leftHandBone = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        if (_leftHandBone == null)
            _leftHandBone = FindChildRecursive(transform, "mixamorig:LeftHand");
        if (_leftHandBone == null)
            _leftHandBone = FindChildRecursive(transform, "CC_Base_L_Hand");
    }

    private void ResolveChainsawProp()
    {
        if (chainsawProp != null)
            return;

        chainsawProp = FindAncestorNamed(rightHandTarget, "BundyProp_Chainsaw");
        if (chainsawProp == null)
            chainsawProp = FindChildRecursive(transform, "BundyProp_Chainsaw");
    }

    private void RestoreCanonicalTargetAnchor()
    {
        if (!overrideAnimatedRightHandTarget || rightHandTarget == null)
            return;

        // The direct-sampled clips contain stale transform curves for this helper
        // object. Restore the measured canonical grip after Animator evaluation so
        // every state presents the same reachable handle target to the solver.
        rightHandTarget.localPosition = rightHandTargetLocalAnchor;
    }

    // The chainsaw clips were authored for the bulkier original pack body and
    // read too adducted (arms pinched against the torso) on the slimmer R29
    // body. This rotates both upper arms away from the torso around the
    // character's forward axis, after Animator evaluation, during locomotion
    // and basic attacks only — paired finishers and staggers keep their
    // authored arm contact. The chainsaw is parented under hand_l, so the saw
    // travels coherently with the offset left arm. Degrees come live from
    // config so the Bundy debug tab can dial it in-game.
    private void ApplyElbowsOutOffset()
    {
        float degrees = BundyPlugin.ModConfig?.ChainsawArmElbowsOutDegrees?.Value ?? 0f;
        if (Mathf.Abs(degrees) < 0.01f || animator == null)
            return;

        int category = ResolveCurrentIkCategory();
        // Locomotion only (was locomotion+basic-attack): attacks read authored
        // and the R37 pass proved these offsets separate the hands from the
        // grip with the solver disabled — keep them away from attack poses.
        if (category != IkCategoryLocomotion)
            return;

        ResolveGenericRightArmChain();
        ResolveLeftUpperArm();
        if (_rightUpperArmBone == null && _leftUpperArmBone == null)
            return;

        Vector3 axis = animator.transform.forward;
        // Positive rotation about forward lifts the +X (right) side outward;
        // the left arm mirrors with the opposite sign.
        if (_rightUpperArmBone != null)
            _rightUpperArmBone.rotation = Quaternion.AngleAxis(degrees, axis) * _rightUpperArmBone.rotation;
        if (_leftUpperArmBone != null)
            _leftUpperArmBone.rotation = Quaternion.AngleAxis(-degrees, axis) * _leftUpperArmBone.rotation;
    }

    private void ResolveLeftUpperArm()
    {
        if (_leftUpperArmBone != null || animator == null)
            return;

        Transform canonicalArmature = FindChildRecursive(animator.transform, "Armature");
        if (canonicalArmature != null)
            _leftUpperArmBone = FindChildRecursive(canonicalArmature, "upperarm_l");
    }

    private void ResolveGenericRightArmChain()
    {
        if (_rightUpperArmBone != null && _rightLowerArmBone != null && _rightHandBone != null)
            return;

        Transform canonicalArmature = animator != null
            ? FindChildRecursive(animator.transform, "Armature")
            : null;
        if (canonicalArmature == null)
            return;

        _rightUpperArmBone = FindChildRecursive(canonicalArmature, "upperarm_r");
        _rightLowerArmBone = FindChildRecursive(canonicalArmature, "lowerarm_r");
        _rightHandBone = FindChildRecursive(canonicalArmature, "hand_r");
    }

    private void ApplyGenericTwoBoneGrip()
    {
        ResolveGenericRightArmChain();
        if (_rightUpperArmBone == null || _rightLowerArmBone == null ||
            _rightHandBone == null || rightHandTarget == null)
        {
            WarnMissingSetupOnce();
            return;
        }

        int category = ResolveCurrentIkCategory();
        float positionWeight = 0f;
        if (!stateGatedIK || category == IkCategoryLocomotion)
            positionWeight = Mathf.Clamp01(rightHandPositionWeight);
        else if (category == IkCategoryBasicAttack && !disableBasicAttackIK)
        {
            UpdateBasicAttackBlend(category);
            positionWeight = Mathf.Lerp(
                Mathf.Clamp01(basicAttackPositionWeight),
                Mathf.Clamp01(basicAttackPeakPositionWeight),
                _basicAttackIkBlend);
        }
        else
        {
            UpdateBasicAttackBlend(category);
        }

        if (positionWeight <= 0.001f)
            return;

        Vector3 shoulder = _rightUpperArmBone.position;
        Vector3 elbow = _rightLowerArmBone.position;
        Vector3 hand = _rightHandBone.position;
        Vector3 requested = Vector3.Lerp(hand, rightHandTarget.position, positionWeight);
        float upperLength = Vector3.Distance(shoulder, elbow);
        float lowerLength = Vector3.Distance(elbow, hand);
        if (upperLength < 0.001f || lowerLength < 0.001f)
            return;

        Vector3 toTarget = requested - shoulder;
        float distance = toTarget.magnitude;
        if (distance < 0.001f)
            return;

        float minimum = Mathf.Abs(upperLength - lowerLength) + 0.001f;
        float maximum = upperLength + lowerLength - 0.001f;
        distance = Mathf.Clamp(distance, minimum, maximum);
        Vector3 direction = toTarget.normalized;
        Vector3 clampedTarget = shoulder + direction * distance;

        Vector3 bendNormal = Vector3.Cross(elbow - shoulder, hand - elbow);
        if (bendNormal.sqrMagnitude < 0.000001f)
            bendNormal = Vector3.Cross(direction, animator.transform.up);
        if (bendNormal.sqrMagnitude < 0.000001f)
            bendNormal = Vector3.Cross(direction, animator.transform.right);
        bendNormal.Normalize();

        Vector3 bendDirection = Vector3.Cross(bendNormal, direction).normalized;
        float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) /
            (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
        Vector3 elbowA = shoulder + direction * along + bendDirection * height;
        Vector3 elbowB = shoulder + direction * along - bendDirection * height;
        Vector3 desiredElbow = Vector3.SqrMagnitude(elbowA - elbow) <= Vector3.SqrMagnitude(elbowB - elbow)
            ? elbowA
            : elbowB;

        Vector3 upperCurrent = _rightLowerArmBone.position - _rightUpperArmBone.position;
        Vector3 upperDesired = desiredElbow - _rightUpperArmBone.position;
        if (upperCurrent.sqrMagnitude > 0.000001f && upperDesired.sqrMagnitude > 0.000001f)
            _rightUpperArmBone.rotation = Quaternion.FromToRotation(upperCurrent, upperDesired) *
                _rightUpperArmBone.rotation;

        Vector3 lowerCurrent = _rightHandBone.position - _rightLowerArmBone.position;
        Vector3 lowerDesired = clampedTarget - _rightLowerArmBone.position;
        if (lowerCurrent.sqrMagnitude > 0.000001f && lowerDesired.sqrMagnitude > 0.000001f)
            _rightLowerArmBone.rotation = Quaternion.FromToRotation(lowerCurrent, lowerDesired) *
                _rightLowerArmBone.rotation;

        float rotationWeight = category == IkCategoryBasicAttack
            ? Mathf.Clamp01(basicAttackRotationWeight)
            : Mathf.Clamp01(rightHandRotationWeight);
        if (rotationWeight > 0.001f)
            _rightHandBone.rotation = Quaternion.Slerp(_rightHandBone.rotation, rightHandTarget.rotation, rotationWeight);
    }

    private void UpdateBasicAttackBlend(int category)
    {
        float blendSeconds = Mathf.Max(0.01f, basicAttackBlendSeconds);
        float target = category == IkCategoryBasicAttack ? 1f : 0f;
        _basicAttackIkBlend = Mathf.MoveTowards(_basicAttackIkBlend, target, Time.deltaTime / blendSeconds);
    }

    private void WarnMissingSetupOnce()
    {
        if (_warnedMissingSetup)
            return;

        _warnedMissingSetup = true;
        LogIkWarning(
            "[Bundy] Chainsaw right-hand IK is disabled because its Animator, target, or required arm chain is missing.");
    }

    private static Transform FindChildRecursive(Transform parent, string childName)
    {
        if (parent == null)
            return null;

        foreach (Transform child in parent)
        {
            if (child.name == childName)
                return child;

            Transform nested = FindChildRecursive(child, childName);
            if (nested != null)
                return nested;
        }

        return null;
    }

    private static Transform FindAncestorNamed(Transform child, string targetName)
    {
        Transform current = child;
        while (current != null)
        {
            if (current.name == targetName)
                return current;
            current = current.parent;
        }

        return null;
    }

    private int ResolveCurrentIkCategory()
    {
        if (_ikCategoryFrame == Time.frameCount)
            return _ikCategoryCached;

        _ikCategoryFrame = Time.frameCount;
        _ikCategoryCached = ResolveCurrentIkCategoryUncached();
        return _ikCategoryCached;
    }

    private int ResolveCurrentIkCategoryUncached()
    {
        if (animator == null || animator.layerCount <= 0)
            return IkCategoryBlocked;

        if (!stateGatedIK)
            return IkCategoryLocomotion;

        if (animator.IsInTransition(0))
        {
            int nextCategory = ClassifyClipInfos(animator.GetNextAnimatorClipInfo(0));
            if (nextCategory != IkCategoryNone)
                return nextCategory;
        }

        return ClassifyClipInfos(animator.GetCurrentAnimatorClipInfo(0));
    }

    private static int ClassifyClipInfos(AnimatorClipInfo[] clips)
    {
        if (clips == null || clips.Length == 0)
            return IkCategoryNone;

        bool sawClip = false;
        bool sawLocomotion = false;

        for (int i = 0; i < clips.Length; i++)
        {
            AnimationClip clip = clips[i].clip;
            if (clip == null)
                continue;

            sawClip = true;

            int category = ClassifyClipName(clip.name);
            if (category == IkCategoryBasicAttack)
                return IkCategoryBasicAttack;

            if (category == IkCategoryLocomotion)
                sawLocomotion = true;
        }

        if (sawLocomotion)
            return IkCategoryLocomotion;

        return sawClip ? IkCategoryBlocked : IkCategoryNone;
    }

    private static int ClassifyClipName(string clipName)
    {
        if (string.IsNullOrEmpty(clipName))
            return IkCategoryBlocked;

        if (clipName.StartsWith("Atk_Attack_", StringComparison.OrdinalIgnoreCase) ||
            clipName.IndexOf("Chainsaw_Attack_", StringComparison.OrdinalIgnoreCase) >= 0 ||
            clipName.IndexOf("_Attack_", StringComparison.OrdinalIgnoreCase) >= 0)
            return IkCategoryBasicAttack;

        // Chainsaw_Taunt_* belongs here, not in the "blocked" fallthrough below. The prop is parented
        // to the LEFT hand, so with the right-hand grip solver at weight 0 the taunt flung a heavy
        // two-handed saw around one-handed — the "weightless balloon" read that kept
        // BundyAIChainsaw.TauntsEnabled off. Locomotion is the correct bucket: it is the full-grip
        // (0.92) case, and like locomotion the taunt is an authored upper-body clip that should keep
        // both hands on the tool. Attacks deliberately stay on their own lower blended weights.
        if (clipName.IndexOf("Chainsaw_Idle", StringComparison.OrdinalIgnoreCase) >= 0 ||
            clipName.IndexOf("Chainsaw_Walk", StringComparison.OrdinalIgnoreCase) >= 0 ||
            clipName.IndexOf("Chainsaw_Run", StringComparison.OrdinalIgnoreCase) >= 0 ||
            clipName.IndexOf("Chainsaw_Turn", StringComparison.OrdinalIgnoreCase) >= 0 ||
            clipName.IndexOf("Chainsaw_Taunt", StringComparison.OrdinalIgnoreCase) >= 0)
            return IkCategoryLocomotion;

        return IkCategoryBlocked;
    }

    private static void LogIkWarning(string message)
    {
        if (BundyPlugin.Log != null)
            BundyPlugin.Log.LogWarning(message);
        else
            Debug.LogWarning(message);
    }
}
