using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TacOps.Editor
{
    [Serializable] public class SurveyPoint
    {
        public string name,id;
        public float[] pos, rotation, size, target;
        public int layer,order,skin;
        public bool flank,stressed;
        public float w,h,angle,orthowidth,scale;
        public Vector3 Pos=>Vec(pos);
        public Vector3 Size=>Vec(size);
        public Quaternion Rot=>rotation==null?Quaternion.identity:new Quaternion(rotation[0],rotation[1],rotation[2],rotation[3]);
        public static Vector3 Vec(float[] data)=>new Vector3(data[0],data[1],data[2]);
    }

    [Serializable] public class EncoreSurvey
    {
        public SurveyPoint[] bounds,markers,views;

        public static string SceneName(string no)
        {
            var maps = Contracts.TacOpsMapCatalog.AllMaps;
            for (int i = 0; i < maps.Length; i++)
                if (Contracts.TacOpsMapCatalog.SectorCode(i) == no) return maps[i].SceneName;
            throw new ArgumentException("Unknown district " + no);
        }

        public static void VerifyDistricts()
        {
            EncoreCourseAudit.Check();
            EncoreBallisticsAudit.Check();
        }

        public Vector4[] Effects()=>markers.Where(p=>p.name=="Fire"||p.name=="Beacon"||p.name=="Flare")
            .Select(p=>new Vector4(p.Pos.x,p.Pos.y+(p.name=="Fire"?.765f:.147f),p.Pos.z,
                p.name=="Fire"?1:p.name=="Flare"?2:3)).ToArray();
        public static string PathFor(string no)=>EncoreMapImporter.Folder+"/"+no+".tacmap";
        public static EncoreSurvey Get(string no)
        {
            var text=AssetDatabase.LoadAllAssetsAtPath(PathFor(no)).OfType<TextAsset>().Single();
            return JsonUtility.FromJson<EncoreSurvey>(text.text);
        }
        public static GameObject CreateArt(string no)
        {
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(PathFor(no));
            if(!model)throw new InvalidDataException("Missing "+PathFor(no));
            return (GameObject)PrefabUtility.InstantiatePrefab(model);
        }
    }

}
