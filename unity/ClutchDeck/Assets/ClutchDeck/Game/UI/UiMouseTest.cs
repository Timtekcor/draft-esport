// TEMP test (-uitest): moves a virtual Input System mouse onto the hub's PACKS tile and clicks it,
// to check that clicks reach uGUI through InputSystemUIInputModule. Logs UITEST OK / UITEST FAIL and quits.
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ClutchDeck.Game
{
    public static class UiMouseTest
    {
        public static IEnumerator Run()
        {
            yield return Ui.Wait(1.5f);
            Debug.Log("[ClutchDeck] UITEST module " + UnityEngine.EventSystems.EventSystem.current?.currentInputModule?.GetType().Name);
            Button target = null;
            foreach (var b in Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude))
                foreach (var t in b.GetComponentsInChildren<Text>()) if (t.text.Contains("PACKS")) target = b;
            if (target == null) { Debug.LogError("UITEST FAIL no PACKS button"); Application.Quit(1); yield break; }
            var rt = (RectTransform)target.transform;
            Vector2 pos = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
            var mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pos }); yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pos }.WithButton(MouseButton.Left, true)); yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pos }.WithButton(MouseButton.Left, false)); yield return null;
            yield return Ui.Wait(0.8f);
            bool ok = Meta.I.Screen == "store";
            Debug.Log((ok ? "UITEST OK" : "UITEST FAIL") + $" screen={Meta.I.Screen} click at {pos}");
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath) ?? ".", "uitest.png"));
            yield return Ui.Wait(0.5f);
            Application.Quit(ok ? 0 : 1);
        }
    }
}
