using UnityEngine;

namespace Wickwild
{
    /// <summary>Tells the endless world to choose what to draw, once the camera has taken its place for this frame.</summary>
    [DefaultExecutionOrder(90)]
    public class ViewKeeper : MonoBehaviour
    {
        public BlockWorld World { get; set; }
        void LateUpdate() => World.ChooseVisible();
    }
}
