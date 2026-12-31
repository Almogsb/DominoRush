using DominoRush.Core.UI;
using UnityEngine;

namespace DominoRush.Core.Boot
{
    public sealed class GreyboxHud : MonoBehaviour
    {
        private GameUiController controller;

        public bool UsingLegacyImGui => false;
        public string OpenSheetName => controller != null ? controller.OpenSheetName : null;
        public GameUiController Controller => controller;
        public bool Visible => controller != null && controller.IsVisible;

        public void SetVisible(bool visible)
        {
            if (controller != null) controller.SetCanvasVisible(visible);
        }

        public void Configure(GreyboxGame owner)
        {
            var host = new GameObject("UiCanvasHost");
            host.transform.SetParent(transform, false);
            controller = host.AddComponent<GameUiController>();
            controller.Configure(owner);
        }

        public void CloseSheet()
        {
            if (controller != null) controller.CloseSheet();
        }

        public void NotifyReset()
        {
            if (controller != null) controller.NotifyReset();
        }
    }
}
