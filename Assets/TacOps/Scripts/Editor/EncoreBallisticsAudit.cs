using System;
using UnityEditor.SceneManagement;
using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Editor
{
    // Short, bidirectional world-space shots through an opening and its adjacent solid.
    // Run against the persisted scenes.
    public static class EncoreBallisticsAudit
    {
        static readonly (string name, int mask)[] Masks = {
            ("player", TacOpsLayers.PlayerBulletHitMask),
            ("enemy", TacOpsLayers.EnemyBulletHitMask),
            ("ffa", TacOpsLayers.FfaBotBulletHitMask)
        };

        public static void Check()
        {
            int total = 0, failed = 0;
            foreach (string no in new[] { "07", "03", "09" })
            {
                string path = "Assets/TacOps/Scenes/" + EncoreSurvey.SceneName(no) + ".unity";
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Physics.SyncTransforms();
                int initial = total, errors = failed;
                void Shot(string label, Vector3 center, Vector3 halfSpan, bool solid)
                {
                    foreach (var mask in Masks)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 from = center - side * halfSpan;
                        bool hit = Physics.Raycast(from, side * halfSpan.normalized, out RaycastHit contact,
                            2f * halfSpan.magnitude, mask.mask, QueryTriggerInteraction.Ignore);
                        total++;
                        if (hit == solid) continue;
                        failed++;
                        string actual = hit ? $"{contact.collider.name} L{contact.collider.gameObject.layer} at {contact.point:F3}" : "clear";
                        Debug.Log($"[Ballistics] {no} {label} {mask.name}/{side} from {from:F3} expected {(solid ? "solid" : "clear")}, got {actual}");
                    }
                }

                void Pair(string label, Vector3 gap, Vector3 metal, Vector3 halfSpan)
                {
                    Shot(label+" gap", gap, halfSpan, false);
                    Shot(label+" solid", metal, halfSpan, true);
                }
                Vector3 X(float d) => Vector3.right * d;
                Vector3 Z(float d) => Vector3.forward * d;
                Vector3 Y(float d) => Vector3.up * d;
                if (no == "07")
                {
                    // The pier handrails terminate at the corner post, not beyond the deck.
                    foreach (var corner in new[]{new Vector3(-61.84f,.982f,56.84f),new Vector3(-61.84f,.982f,-59.84f),
                        new Vector3(-40.16f,.982f,56.84f),new Vector3(61.84f,.982f,-59.84f)})
                        Pair("pier return "+corner,corner+Z(Mathf.Sign(corner.z)*.12f),corner,X(.082f));
                    void Tug(string place, Vector3 center, float yaw)
                    {
                        Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                        // Center pillar is 0.113 m forward of the OBB center.
                        Pair("tug "+place, center + turn * Z(.15f) + Y(.122f),
                            center - turn * Z(.113f) + Y(.122f), turn * X(1.18f));
                        Pair("tug front "+place, center + Y(.26f),
                            center + turn * X(.87f) + Y(.26f), turn * Z(1.15f));
                        Shot("tug roof "+place, center + Y(.753f), turn * X(1.18f), true);
                    }
                    Tug("deck", new Vector3(14.489f,3.88f,4.518f), -7f);
                    Tug("yard", new Vector3(-8.478f,2.08f,-24.252f), 15f);
                    Tug("quay", new Vector3(-37.008f,2.08f,42.332f), -78f);
                    foreach (int s in new[]{-1,1})
                    {
                        foreach (Vector3 landing in new[]{new Vector3(-33.4f,0,19),new Vector3(53.7f,0,2)})
                        {
                            Vector3 mid = landing + Z(s * 2.695f);
                            Pair($"landing {landing.x}/{s}", mid + Y(1.58f), mid + X(1.10f) + Y(2.035f), Z(.42f));
                            Shot("landing upright", mid + X(2.21f) + Y(1.58f), Z(.42f), true);
                        }
                        Quaternion q = Quaternion.Euler(0,30,0);
                        Vector3 origin = new Vector3(-40.53f,0,30.81f);
                        Pair("crane lower "+s, origin + q*Z(s*2.53f) + Y(1.65f),
                            origin + q*new Vector3(.33f,3f,s*2.345f), q*Z(.76f));
                        Pair("crane upper "+s, origin + q*Z(s*1.94f) + Y(5.62f),
                            origin + q*new Vector3(.33f,6.95f,s*1.675f), q*Z(.76f));
                    }
                    Pair("transfer shelf", new Vector3(-48.927f,1.28f,-47.121f),
                        new Vector3(-48.927f,1.3704f,-47.121f), X(.43f));
                    Quaternion flatbed = Quaternion.Euler(0,8,0);
                    Vector3 trailer = new Vector3(3.38f,0,-31.687f);
                    Pair("flatbed", trailer+Y(.245f), trailer + flatbed*Z(-1.929f) + Y(.432f), flatbed*X(1.48f));
                    Pair("wire", new Vector3(-27.16f,.3946f,15.44f),new Vector3(-27.16f,.3145f,15.44f),X(.28f));
                }
                else if (no == "03")
                {
                    Pair("stockroom shelf", new Vector3(13.11f,.894f,1.15f),
                        new Vector3(13.11f,.98625f,1.15f), Z(.43f));
                    Quaternion bus = Quaternion.Euler(0,31.67f,0);
                    // Stop just inside the bus so the separate breakable pane stays out of the test.
                    Vector3 seat = new Vector3(-11.758f,1.5f,-7.796f) + bus * X(.1f);
                    Pair("bus seats", seat, seat-bus*Z(.24f),bus*X(.405f));
                    Quaternion pier = Quaternion.Euler(0,12.1f,0);
                    Vector3 post = new Vector3(-7.468f,1.52f,14.012f);
                    Pair("pier", post + pier*Z(1.155f),post,pier*X(1.45f));
                }
                else if (no == "09")
                {
                    Shot("groomer window",new Vector3(-11.6795f,2.482f,-19.904f),
                        new Vector3(.6705f,0,1.21f),false);
                    Shot("sled gap",new Vector3(8.6985f,.696f,-7.087f),
                        new Vector3(.6545f,0,-.2f),false);
                    Pair("ski rack", new Vector3(3.693f,1.086f,-7.595f),
                        new Vector3(3.693f,1.326f,-7.595f), Z(.305f));
                    Pair("lookout corner",new Vector3(-25.444f,4.64f,22.463f),
                        new Vector3(-25.7515f,4.64f,21.591f),X(.13f));
                    Pair("mesh railing", new Vector3(-16.67f,4.57f,12.931f),
                        new Vector3(-16.67f,5.11f,12.931f), Z(.25f));
                    Pair("stone silhouette", new Vector3(-4.9595f,1.727f,19.2925f),
                        new Vector3(-5.715f,1.727f,17.516f),new Vector3(-2.0305f,0,.8635f));
                }
                else throw new ArgumentException("Unknown district " + no);
                Debug.Log($"[Ballistics] {no} rays={total-initial} failures={failed-errors}");
            }
            Debug.Log($"[Ballistics] total={total} failures={failed}");
            if (failed > 0 || total == 0)
                throw new InvalidOperationException($"Ballistic audit failed ({failed}/{total})");
        }
    }
}
