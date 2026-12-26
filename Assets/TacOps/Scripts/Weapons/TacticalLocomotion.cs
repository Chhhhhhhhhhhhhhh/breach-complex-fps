using System;
using UnityEngine;

namespace TacOps.Weapons
{
    // Shared curves extracted from the package's gun-additive layer.
    public sealed class TacticalLocomotion : ScriptableObject
    {
        [Serializable]
        public struct Track
        {
            public Vector3[] positions, rotations;
            public float seconds;

            public void Sample(float phase, out Vector3 pos, out Vector3 euler)
            {
                float f = Mathf.Clamp01(phase) * (positions.Length - 1);
                int i = Mathf.Min((int)f, positions.Length - 2);
                pos = Vector3.LerpUnclamped(positions[i], positions[i+1], f - i);
                euler = Vector3.LerpUnclamped(rotations[i], rotations[i+1], f - i);
            }
        }

        public Track idle, walk, sprint, takeoff, air, land;
    }
}
