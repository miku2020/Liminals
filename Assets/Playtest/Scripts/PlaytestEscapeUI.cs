using UnityEngine;
using UnityEngine.SceneManagement;

namespace Liminals.Playtest
{
    [DisallowMultipleComponent]
    public sealed class PlaytestEscapeUI : MonoBehaviour
    {
        private static PlaytestEscapeUI instance;

        [SerializeField] private string heading = "You escaped";
        [SerializeField] private string restartLabel = "Restart";

        private bool escaped;
        private GUIStyle backgroundStyle;
        private GUIStyle headingStyle;
        private GUIStyle buttonStyle;

        private void Awake()
        {
            instance = this;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                Time.timeScale = 1f;
                instance = null;
            }
        }

        public static void Show()
        {
            if (instance == null)
            {
                Debug.LogError($"{nameof(PlaytestEscapeUI)} is missing from the Playtest scene.");
                return;
            }

            instance.Escape();
        }

        private void Escape()
        {
            if (escaped)
            {
                return;
            }

            escaped = true;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            PlaytestFirstPersonController controller =
                FindAnyObjectByType<PlaytestFirstPersonController>();
            if (controller != null)
            {
                controller.enabled = false;
            }
        }

        private void OnGUI()
        {
            if (!escaped)
            {
                return;
            }

            EnsureStyles();

            Color previousColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.9f);
            GUI.Box(
                new Rect(0f, 0f, Screen.width, Screen.height),
                GUIContent.none,
                backgroundStyle);
            GUI.color = previousColor;
            GUI.Label(
                new Rect(0f, Screen.height * 0.32f, Screen.width, 70f),
                heading,
                headingStyle);

            if (GUI.Button(
                    new Rect(
                        Screen.width * 0.5f - 100f,
                        Screen.height * 0.52f,
                        200f,
                        48f),
                    restartLabel,
                    buttonStyle))
            {
                Restart();
            }
        }

        private void EnsureStyles()
        {
            if (headingStyle != null)
            {
                return;
            }

            backgroundStyle = new GUIStyle(GUI.skin.box);
            headingStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 42,
                fontStyle = FontStyle.Bold
            };
            headingStyle.normal.textColor = Color.white;

            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 22
            };
        }

        private static void Restart()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
