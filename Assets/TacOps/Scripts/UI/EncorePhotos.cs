using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using static TacOps.UI.EncoreUI;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        bool savingShot;
        GameObject shotMessage;
        void TickPhotos(Keyboard keyboard)
        {
            if (savingShot || !home || !face) return;
            if (keyboard!=null && keyboard.f12Key.wasPressedThisFrame && !_isSettingsOpen)
                StartCoroutine(SavePhoto());
        }

        IEnumerator SavePhoto()
        {
            savingShot=true;
            if (shotMessage) shotMessage.SetActive(false);
            string filename=null;
            try
            {
                string dir=Path.Combine(Application.persistentDataPath,"Screenshots");
                Directory.CreateDirectory(dir);
                filename=Path.Combine(dir,"Encore-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".png");
                // Unity queues this after all canvas cameras, including pause and results.
                ScreenCapture.CaptureScreenshot(filename);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Encore] Photo unavailable: "+e.Message);
                filename=null;
            }
            yield return null;
            float end=Time.realtimeSinceStartup+8;
            while (filename!=null && !File.Exists(filename) && Time.realtimeSinceStartup<end) yield return null;
            bool ok=filename!=null && File.Exists(filename);
            if (ok) Debug.Log("[Encore] Saved game frame "+filename);
            if (!shotMessage)
            {
                var toast=Center(home.GetComponentInParent<Canvas>(true).transform,"Photo notice",350,54);
                toast.anchoredPosition=new Vector2(0,-350);
                Box(toast,"Plate",0,0,350,54,RGB(0x09131E,.96f));
                Box(toast,"Mark",0,0,4,54,Gold);
                Caption(toast,"",0,0,350,54,22,Frost,Middle);
                shotMessage=toast.gameObject;
            }
            shotMessage.transform.SetAsLastSibling();
            shotMessage.GetComponentInChildren<TMPro.TMP_Text>(true).text=ok ?
                L("截图已保存","Screenshot saved") : L("截图保存失败","Could not save screenshot");
            shotMessage.SetActive(true);
            yield return new WaitForSecondsRealtime(1.25f);
            if (shotMessage) shotMessage.SetActive(false);
            savingShot=false;
        }
    }
}
