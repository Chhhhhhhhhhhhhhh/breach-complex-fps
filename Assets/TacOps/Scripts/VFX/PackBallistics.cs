using UnityEngine;

namespace TacOps.VFX
{
    // A build-local dependency list. Source art and this generated asset stay
    // outside the public tree. Imported meshes keep their UVs and tangents.
    public sealed class PackBallistics : ScriptableObject
    {
        public Mesh[] cases;
        public Material[] finishes;
        public GameObject[] flashes;
    }
}
