using UnityEngine;

namespace Liminals.Playtest
{
    public sealed class PlaytestPortableObject : PortableObject
    {
        public override void EnterPortalCollider()
        {
            base.EnterPortalCollider();
            graphicsClone.GetComponent<Renderer>().enabled = false;
        }

        public override void Teleport(Transform fromPortal, Transform toPortal, Vector3 pos, Quaternion rot)
        {
            Rigidbody body = GetComponent<Rigidbody>();
            Quaternion rotation = toPortal.rotation * Quaternion.Inverse(fromPortal.rotation);
            body.linearVelocity = rotation * body.linearVelocity;
            body.angularVelocity = rotation * body.angularVelocity;
            body.position = pos;
            body.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            Physics.SyncTransforms();

            PlaytestFirstPersonController controller = GetComponent<PlaytestFirstPersonController>();
            if (controller != null)
                controller.OnTeleported();
        }
    }
}
