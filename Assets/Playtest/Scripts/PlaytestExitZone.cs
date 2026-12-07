using UnityEngine;

namespace Liminals.Playtest
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PlaytestExitZone : MonoBehaviour
    {
        private void Awake()
        {
            GetComponent<BoxCollider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<PlaytestFirstPersonController>() != null)
            {
                PlaytestEscapeUI.Show();
            }
        }
    }
}
