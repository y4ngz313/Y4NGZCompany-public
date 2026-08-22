using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Contracts.ShadowRaid;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteDriveCarrier
    {
        internal const float QualifyingHeavyStunSeconds = 2.5f;
        private const float PickupDistance = 2.1f;
        private const float HandoffDistance = 2.25f;

        private readonly BlacksiteSoldierAI _soldier;

        internal BlacksiteDriveCarrier(BlacksiteSoldierAI soldier)
        {
            _soldier = soldier;
        }

        internal bool TryPickupServer(BreachHardDriveItem drive)
        {
            if (_soldier == null
                || drive == null
                || !_soldier.IsServerAuthorityForSquad
                || _soldier.isEnemyDead
                || _soldier.ReplicatedStunned
                || Vector3.Distance(_soldier.transform.position, drive.transform.position) > PickupDistance
                || !drive.CanBePickedUpBySoldier)
            {
                return false;
            }

            return drive.SetSoldierCarrierServer(_soldier, "reserved recovery pickup");
        }

        internal bool TryVisibleHandoffServer(
            BreachHardDriveItem drive,
            BlacksiteSoldierAI recipient)
        {
            if (_soldier == null
                || recipient == null
                || drive == null
                || _soldier.isEnemyDead
                || recipient.isEnemyDead
                || recipient.ReplicatedStunned
                || Vector3.Distance(_soldier.transform.position, recipient.transform.position) > HandoffDistance)
            {
                return false;
            }

            _soldier.StopForWorldInteraction(0.45f);
            recipient.StopForWorldInteraction(0.45f);
            _soldier.FaceWorldInteraction(recipient.transform.position);
            recipient.FaceWorldInteraction(_soldier.transform.position);
            return drive.SetSoldierCarrierServer(recipient, "visible squad handoff");
        }

        internal void DropServer(string reason)
        {
            if (_soldier == null || !_soldier.IsServerAuthorityForSquad)
                return;
            if (!BlacksiteHardDriveObjectiveService.TryGetDriveForCarrier(_soldier, out BreachHardDriveItem drive))
                return;
            drive.DropFromSoldierServer(ResolveReachableDropPoint(_soldier.transform.position), reason);
        }

        internal static void ApplyHeldVisual(
            BreachHardDriveItem drive,
            BlacksiteSoldierAI carrier)
        {
            if (drive == null || carrier == null || drive.PhysicsProp == null)
                return;

            PhysicsProp prop = drive.PhysicsProp;
            prop.playerHeldBy = null;
            prop.heldByPlayerOnServer = false;
            prop.isPocketed = false;
            prop.isHeld = false;
            prop.isHeldByEnemy = true;
            prop.grabbable = false;
            prop.hasHitGround = false;
            prop.isInShipRoom = false;
            prop.isInElevator = false;
            prop.isInFactory = !carrier.isOutside;
            prop.parentObject = carrier.DriveCarryAnchor;
            prop.EnablePhysics(enable: false);
            prop.EnableItemMeshes(enable: true);
        }

        internal static void ApplyLooseVisual(
            BreachHardDriveItem drive,
            Vector3 worldPosition)
        {
            if (drive == null || drive.PhysicsProp == null)
                return;

            PhysicsProp prop = drive.PhysicsProp;
            Transform props = StartOfRound.Instance?.propsContainer;
            prop.parentObject = null;
            prop.transform.SetParent(props, worldPositionStays: true);
            prop.transform.position = worldPosition;
            prop.playerHeldBy = null;
            prop.heldByPlayerOnServer = false;
            prop.isPocketed = false;
            prop.isHeld = false;
            prop.isHeldByEnemy = false;
            prop.grabbable = true;
            prop.hasHitGround = false;
            bool inShip = StartOfRound.Instance?.shipInnerRoomBounds != null
                && StartOfRound.Instance.shipInnerRoomBounds.bounds.ClosestPoint(worldPosition) == worldPosition;
            prop.isInShipRoom = inShip;
            prop.isInElevator = inShip;
            prop.isInFactory = worldPosition.y < -80f;
            prop.fallTime = 0f;
            prop.EnablePhysics(enable: true);
            prop.EnableItemMeshes(enable: true);
            prop.startFallingPosition = props != null
                ? props.InverseTransformPoint(worldPosition)
                : prop.transform.localPosition;
            prop.targetFloorPosition = prop.startFallingPosition;
            prop.DiscardItemFromEnemy();
        }

        internal static void ApplyExtractedVisual(
            BreachHardDriveItem drive,
            Transform extractionAnchor)
        {
            if (drive == null || drive.PhysicsProp == null || extractionAnchor == null)
                return;

            PhysicsProp prop = drive.PhysicsProp;
            prop.playerHeldBy = null;
            prop.heldByPlayerOnServer = false;
            prop.isHeld = false;
            prop.isHeldByEnemy = true;
            prop.grabbable = false;
            prop.parentObject = extractionAnchor;
            prop.EnablePhysics(enable: false);
            prop.EnableItemMeshes(enable: true);
        }

        // Shared with the hosted-weapon death drop (#316), which wants a soldier's corpse to leave
        // its rifle on the same reachable floor the hard drive would have landed on.
        internal static Vector3 ResolveReachableDropPoint(Vector3 origin)
        {
            Vector3[] offsets =
            {
                Vector3.zero,
                Vector3.forward * 1.1f,
                Vector3.right * 1.1f,
                Vector3.left * 1.1f,
                Vector3.back * 1.1f
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                if (NavMesh.SamplePosition(origin + offsets[i], out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                    return hit.position + Vector3.up * 0.12f;
            }
            return origin + Vector3.up * 0.12f;
        }
    }
}
