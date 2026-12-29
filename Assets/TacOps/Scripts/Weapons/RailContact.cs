using UnityEngine;
namespace TacOps.Weapons
{
    // Finger rotations sampled from the attachment's authored gripping pose.
    public sealed class RailContact : MonoBehaviour
    {
        public Transform palm;
        public string[] fingers;
        public Quaternion[] pose;
    }
}
