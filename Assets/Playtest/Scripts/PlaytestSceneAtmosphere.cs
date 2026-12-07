using UnityEngine;

namespace Liminals.Playtest
{
    [DisallowMultipleComponent]
    public sealed class PlaytestSceneAtmosphere : MonoBehaviour
    {
        [SerializeField] private Color fogColor = new Color(0.42f, 0.45f, 0.46f);
        [SerializeField, Min(0f)] private float fogDensity = 0.018f;

        private void Awake()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
        }
    }
}
