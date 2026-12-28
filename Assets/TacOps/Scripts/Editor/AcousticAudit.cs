using System;
using System.Reflection;
using TacOps.Audio;
using TacOps.Contracts;
using UnityEngine;

namespace TacOps.Editor
{
    // Execute TacOps.Editor.AcousticAudit.Check without opening or saving any game scene.
    public static class AcousticAudit
    {
        public static void Check()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var measure = typeof(TacOpsAudioManager).GetMethod("MeasureRoom", flags);
            var coverage = typeof(TacOpsAudioManager).GetMethod("ShotCoverage", flags);
            int mask = 1 << TacOpsLayers.Environment;
            int checks = 0;
            var root = new GameObject("Acoustic fixture") { hideFlags = HideFlags.HideAndDontSave };
            Vector3 position = root.transform.position = new Vector3(580f, 1470f, 725f);
            BoxCollider Box(Vector3 center, Vector3 size)
            {
                var go = new GameObject("Panel") { layer = TacOpsLayers.Environment };
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = center;
                var panel = go.AddComponent<BoxCollider>();
                panel.size = size;
                return panel;
            }
            void Assert(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Acoustics " + name);
                checks++;
            }
            float Value(object response, string name) =>
                (float)response.GetType().GetField(name).GetValue(response);
            Vector3 Bearing(object response) =>
                (Vector3)response.GetType().GetField("Bearing").GetValue(response);
            object Sample(Vector3 point)
            {
                Physics.SyncTransforms();
                return measure.Invoke(null, new object[] { point, mask, 12f, 10.5f });
            }
            float Path()
            {
                Physics.SyncTransforms();
                return (float)coverage.Invoke(null, new object[]
                {
                    position, position + Vector3.forward * 9f, mask
                });
            }

            try
            {
                var panel = Box(new Vector3(0,0,4), new Vector3(4,4,.1f));
                panel.isTrigger = true;
                var field = Sample(position);
                Assert(Value(field,"Return") == 0f && Value(field,"Enclosure") == 0f, "open sky");
                Assert(Path() == 0f, "ignore triggers");
                panel.isTrigger = false;
                Assert(Mathf.Approximately(Path(),1f), "covered");
                panel.transform.localPosition += Vector3.right * 1.92f;
                float partial = Path();
                Assert(partial > .5f && partial < .8f, "door frame");
                panel.enabled = false;
                Assert(Path() == 0f, "open door");

                var right = Box(new Vector3(1.05f,0,0),new Vector3(.1f,14,24));
                var close = Sample(position);
                var far = Sample(position - Vector3.right * 4f);
                Assert(Value(close,"Enclosure") < .10f, "a facade is not a roof");
                Assert(Value(close,"Return") > Value(far,"Return") && Value(far,"Return") > .01f, "receding wall");
                Assert(Bearing(close).x > .9f, "right wall");
                Assert(Value(far,"Delay") > Value(close,"Delay") + .02f, "round-trip delay");
                Assert(Value(close,"Cutoff") > Value(far,"Cutoff"), "air absorption");
                right.transform.localPosition = Vector3.left * 1.05f;
                Assert(Bearing(Sample(position)).x < -.9f, "left wall");
                right.enabled = false;

                object Room(float radius, float ceiling)
                {
                    for (int i = -1; i < 2; i += 2)
                    {
                        Box(Vector3.right * (radius + .05f) * i, new Vector3(.1f,15,22));
                        Box(Vector3.forward * (radius + .05f) * i, new Vector3(22,15,.1f));
                    }
                    Box(Vector3.up * (ceiling + .05f), new Vector3(22,.1f,22));
                    return Sample(position);
                }
                var hall = Room(6f,5.5f);
                var booth = Room(2f,1.4f);
                Assert(Value(booth,"Enclosure") > .85f && Value(hall,"Enclosure") > .85f, "roof and four walls");
                Assert(Value(booth,"Size") + .4f < Value(hall,"Size"), "room scale");
                Assert(Value(booth,"Delay") < Value(hall,"Delay"), "first reflection");
                Assert(Bearing(booth).magnitude < .02f && Bearing(hall).magnitude < .02f, "balanced sides");
                Debug.Log($"[Acoustics] {checks} passed. Wall {Value(close,"Delay")*1000f:F1} ms, " +
                          $"booth {Value(booth,"Delay")*1000f:F1} ms, hall {Value(hall,"Delay")*1000f:F1} ms, " +
                          $"door coverage {partial:P0}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                Physics.SyncTransforms();
            }
        }
    }
}
