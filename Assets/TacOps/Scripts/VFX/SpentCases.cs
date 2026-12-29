using System.Collections.Generic;
using TacOps.Contracts;
using TacOps.Core;
using UnityEngine;

namespace TacOps.VFX
{
    public sealed partial class TacOpsVfxManager
    {
        private sealed class ShellCasingItem
        {
            public GameObject Root;
            public MeshFilter Mesh;
            public MeshRenderer Renderer;
            public Vector3 Velocity, AngularVelocity, Scale;
            public float Elapsed, Lifetime, Radius, RollTime;
            public int BounceCount;
            public bool IsResting, Hull;
        }

        private Mesh _straightMesh, _hullMesh;
        private Material[] _brassParts, _hullParts;

        // Normalized to the case radius in X/Y and full case length along local Z.
        // The extractor groove and a folded mouth catch small moving highlights as the spent case rolls.
        private static Mesh CaseMesh(float neck, bool hull)
        {
            const int sides = 10;
            Vector2[] profile = {
                new(.04f,-.5f), new(1f,-.5f), new(1f,-.44f), new(.83f,-.425f),
                new(.83f,-.38f), new(.97f,-.35f), new(.97f,-.24f), new(.95f,.2f),
                new(neck,.32f), new(neck,.5f), new(neck*.8f,.5f), new(neck*.8f,.29f), new(.03f,.25f)
            };
            var points = new Vector3[sides*profile.Length];
            var metal = new List<int>();
            var plastic = new List<int>();
            for (int ring=0; ring<profile.Length; ring++)
            for (int k=0; k<sides; k++)
            {
                float a=2f*Mathf.PI*k/sides;
                Vector2 q=profile[ring];
                int i=ring*sides+k;
                points[i]=new Vector3(Mathf.Cos(a)*q.x, Mathf.Sin(a)*q.x, q.y);
                if (ring==0) continue;
                int j=ring*sides+(k+1)%sides;
                var tris=hull && ring>6 ? plastic : metal;
                tris.Add(i-sides); tris.Add(j-sides); tris.Add(i);
                tris.Add(j-sides); tris.Add(j); tris.Add(i);
            }
            var mesh=new Mesh { name="Spent case", vertices=points, subMeshCount=hull?2:1 };
            mesh.SetTriangles(metal,0);
            if (hull) mesh.SetTriangles(plastic,1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void BuildHullMaterials()
        {
            var hull = new Material(_brassCasingMat) { name="Lacquered hull" };
            hull.SetColor(BaseColorId, new Color(.56f,.064f,.035f));
            if (hull.HasProperty("_Metallic")) hull.SetFloat("_Metallic",.015f);
            if (hull.HasProperty("_Smoothness")) hull.SetFloat("_Smoothness",.31f);
            _ownedAssets.Add(hull);
            _brassParts = new[]{_brassCasingMat};
            _hullParts = new[]{_brassCasingMat,hull};
        }

        private static Vector2 CaseSize(WeaponId weapon)
        {
            switch (weapon)
            {
                case WeaponId.M1911: return new(.006f,.023f);
                case WeaponId.HC50: return new(.007f,.033f);
                case WeaponId.MP7: return new(.0042f,.019f);
                case WeaponId.M870:
                case WeaponId.Chigurh: return new(.0098f,.063f);
                case WeaponId.KR76: return new(.0058f,.039f);
                case WeaponId.MG55: return new(.006f,.051f);
                case WeaponId.SR7: return new(.006f,.051f);
                case WeaponId.Oryx: return new(.0074f,.068f);
                default: return new(.0048f,.045f);
            }
        }

        public void SpawnShellCasing(Vector3 position, Quaternion rotation, Vector3 velocity)
            => SpawnShellCasing(position, rotation, velocity, _currentPlayerWeaponId);

        internal void SpawnShellCasing(Vector3 position, Quaternion rotation, Vector3 velocity, WeaponId weapon)
        {
            if (_shellPool != null) ThrowOrScheduleCase(position, rotation, velocity, weapon);
        }

        private void SpawnSpentCase(Vector3 position, Quaternion rotation, Vector3 velocity,
            WeaponId weapon, bool link, Vector3 spin)
        {
            int limit=TacOpsGraphicsSettings.CurrentPreset == UserSettingsData.GraphicsPresetLow ? 16 : 32;
            while (_activeShells.Count >= limit)
            {
                _shellPool.Release(_activeShells[0]);
                _activeShells.RemoveAt(0);
            }
            var shell = _shellPool.Get();
            bool hull = weapon==WeaponId.M870 || weapon==WeaponId.Chigurh;
            shell.Hull=hull;
            if (!BindPackCase(shell, weapon, link))
            {
                shell.Renderer.sharedMaterials=hull?_hullParts:_brassParts;
                shell.Mesh.sharedMesh=hull?_hullMesh:
                    (weapon==WeaponId.M1911 || weapon==WeaponId.MP7 ? _straightMesh : _shellMesh);
            }
            var size=link ? new Vector2(.009f,.024f) : CaseSize(weapon);
            shell.Radius=size.x;
            shell.Scale=new Vector3(size.x,size.x,size.y);
            var tr=shell.Root.transform;
            tr.localScale=shell.Scale;
            // Do not launch a case through a wall when the player is leaning against it.
            Camera cam=ResolveMainCamera();
            Vector3 origin=cam?cam.transform.position:position;
            Vector3 travel=position+velocity.normalized*.035f-origin;
            if (travel.sqrMagnitude>.0001f && Physics.Raycast(origin,travel.normalized,out RaycastHit block,
                travel.magnitude+size.x,TacOpsLayers.WorldGeometryMask,QueryTriggerInteraction.Ignore))
                position=block.point+block.normal*(size.x+.003f);
            else position=origin+travel;
            tr.SetPositionAndRotation(position,rotation);
            shell.Velocity=velocity*(hull?.82f:.94f)+Vector3.up*.19f;
            shell.AngularVelocity=spin * Mathf.Clamp(.042f/size.y,.62f,1.34f);
            shell.Elapsed=shell.RollTime=0;
            shell.Lifetime=limit==16?1.6f:2.1f;
            shell.BounceCount=0;
            shell.IsResting=false;
            _activeShells.Add(shell);
        }

        private static void BounceCase(ShellCasingItem shell, Vector3 normal)
        {
            float closing=Mathf.Max(0,-Vector3.Dot(shell.Velocity,normal));
            var tangent=Vector3.ProjectOnPlane(shell.Velocity,normal);
            float elasticity=shell.Hull?.32f:.45f;
            float speed=closing*elasticity/(1f+.46f*shell.BounceCount);
            shell.Velocity=tangent*(shell.Hull?.58f:.72f)+normal*speed;
            shell.AngularVelocity=shell.AngularVelocity*.54f+Vector3.Cross(normal,tangent)*85f;
            shell.BounceCount++;
            if (normal.y>.62f && (speed < .38f || shell.BounceCount>=4))
            {
                shell.RollTime=.18f;
                shell.Velocity=Vector3.ClampMagnitude(tangent*.55f,1.1f);
            }
        }

        private static void StepCase(ShellCasingItem shell, float dt)
        {
            var tr=shell.Root.transform;
            Vector3 from=tr.position;
            if (shell.RollTime>0f)
            {
                // A short roll follows the actual contact plane. A missing support means a stair edge.
                Vector3 probe=from+shell.Velocity*dt+Vector3.up*.04f;
                if (Physics.Raycast(probe,Vector3.down,out RaycastHit floor,.08f,
                        TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore) && floor.normal.y>.62f)
                {
                    Vector3 axis=Vector3.ProjectOnPlane(tr.forward,floor.normal);
                    if(axis.sqrMagnitude<.001f) axis=Vector3.Cross(tr.right,floor.normal);
                    var rot=Quaternion.LookRotation(axis.normalized,floor.normal);
                    shell.RollTime=Mathf.Max(0f,shell.RollTime-dt);
                    shell.Velocity=Vector3.ProjectOnPlane(shell.Velocity,floor.normal)*Mathf.Exp(-13f*dt);
                    shell.IsResting=shell.RollTime<=0f;
                    tr.SetPositionAndRotation(floor.point+floor.normal*(shell.Radius+.0004f),
                        shell.IsResting?rot:Quaternion.Slerp(tr.rotation,rot,1f-Mathf.Exp(-34f*dt)));
                    return;
                }
                shell.RollTime=0;
            }
            var gravity=Vector3.down*9.81f;
            var delta=(shell.Velocity+gravity*(.5f*dt))*dt;
            shell.Velocity+=gravity*dt;
            float distance=delta.magnitude;
            if (distance>.00001f && Physics.SphereCast(from,shell.Radius,delta/distance,out var hit,
                distance,TacOpsLayers.WorldGeometryMask,QueryTriggerInteraction.Ignore))
            {
                tr.position=hit.point+hit.normal*(shell.Radius+.0005f);
                BounceCase(shell,hit.normal);
            }
            else tr.position=from+delta;
            tr.Rotate(shell.AngularVelocity*dt,Space.World);
        }

        private void TickShellCasings(float dt)
        {
            int steps=Mathf.Clamp(Mathf.CeilToInt(dt*60f),1,4);
            float h=Mathf.Min(dt,.08f)/steps;
            for(int i=_activeShells.Count-1;i>=0;i--)
            {
                var item=_activeShells[i];
                item.Elapsed+=dt;
                if(item.Elapsed>=item.Lifetime)
                {
                    _activeShells.RemoveAt(i);
                    _shellPool.Release(item);
                    continue;
                }
                for(int k=0;k<steps && !item.IsResting;k++) StepCase(item,h);
                float remaining=item.Lifetime-item.Elapsed;
                if (remaining<.16f) item.Root.transform.localScale=item.Scale*(remaining/.16f);
            }
        }
    }
}
