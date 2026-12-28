using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    // Arms and thighs can bear the first impact when the torso rests against cover.
    public sealed class TacOpsBodyContact : MonoBehaviour
    {
        internal TacOpsEnemyRagdoll Owner;
        internal bool LoadBearing;

        private void OnCollisionEnter(Collision other)
        {
            if (!Owner || other.contactCount == 0 || (TacOpsLayers.WorldGeometryMask &
                (1 << other.gameObject.layer)) == 0) return;

            for (int i = 0; i < other.contactCount; i++)
            {
                var contact = other.GetContact(i);
                float speed = Mathf.Abs(Vector3.Dot(other.relativeVelocity, contact.normal));
                if (LoadBearing) Owner.QueueContact(contact.normal, speed);
                if (contact.normal.y >= .45f && speed > 1.2f) Owner.BodyLanded(contact.point, speed);
            }
        }
    }
}
