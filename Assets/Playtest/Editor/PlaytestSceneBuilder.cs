#if UNITY_EDITOR
using System.Collections.Generic;
using Liminals.Playtest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Liminals.Playtest.Editor
{
    public static class PlaytestSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/Playtest.unity";
        private const string SourcePortalPath = "Assets/Portals/Portal.prefab";
        private const string PlaytestPortalPath = "Assets/Playtest/PlaytestPortal.prefab";

        [MenuItem("Liminals/Playtest/Rebuild portals and scene systems")]
        public static void Rebuild()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject portalPrefab = EnsurePortalPrefab();
            if (portalPrefab == null)
            {
                return;
            }

            RebuildPortals(portalPrefab);
            RebuildSceneSystems();
            ConfigureSceneRendering();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                Debug.LogError("Failed to save the Playtest scene.");
                return;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("Playtest scene portals, safety, fog, and escape flow rebuilt.");
        }

        private static GameObject EnsurePortalPrefab()
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePortalPath);
            if (source == null)
            {
                Debug.LogError($"Portal template not found at {SourcePortalPath}.");
                return null;
            }

            GameObject instance = PrefabUtility.InstantiatePrefab(source) as GameObject;
            if (instance == null)
            {
                Debug.LogError("The portal template could not be instantiated.");
                return null;
            }

            instance.name = "Playtest Portal";
            if (instance.GetComponent<PlaytestPortalInjection>() == null)
            {
                instance.AddComponent<PlaytestPortalInjection>();
            }

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, PlaytestPortalPath);
            Object.DestroyImmediate(instance);
            AssetDatabase.SaveAssets();
            return saved;
        }

        private static void RebuildPortals(GameObject portalPrefab)
        {
            Portal[] existing = Object.FindObjectsByType<Portal>(FindObjectsInactive.Include);
            var replacements = new Dictionary<Portal, Portal>();

            foreach (Portal oldPortal in existing)
            {
                Transform oldTransform = oldPortal.transform;
                Transform parent = oldTransform.parent;
                GameObject instance =
                    PrefabUtility.InstantiatePrefab(portalPrefab, parent) as GameObject;
                if (instance == null)
                {
                    throw new System.InvalidOperationException(
                        "Could not instantiate the Playtest portal prefab.");
                }

                Undo.RegisterCreatedObjectUndo(instance, "Create Playtest portal");
                instance.name = oldPortal.name;
                instance.transform.localPosition = oldTransform.localPosition;
                instance.transform.localRotation = oldTransform.localRotation;
                instance.transform.localScale = oldTransform.localScale;

                Portal replacement = instance.GetComponent<Portal>();
                if (replacement == null)
                {
                    throw new System.InvalidOperationException(
                        "The Playtest portal prefab has no Portal component.");
                }

                replacements.Add(oldPortal, replacement);
            }

            foreach (KeyValuePair<Portal, Portal> replacement in replacements)
            {
                Portal linked = replacement.Key.GetLinked();
                if (linked == null || !replacements.TryGetValue(linked, out Portal newLinked))
                {
                    Debug.LogError(
                        $"Portal '{replacement.Key.name}' has no replacement for its linked portal.",
                        replacement.Key);
                    continue;
                }

                SerializedObject serialized = new SerializedObject(replacement.Value);
                serialized.FindProperty("linked").objectReferenceValue = newLinked;
                serialized.FindProperty("recursionLimit").intValue = 1;
                serialized.FindProperty("nearClipOffset").floatValue = 0.035f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            foreach (Portal oldPortal in existing)
            {
                Undo.DestroyObjectImmediate(oldPortal.gameObject);
            }
        }

        private static void RebuildSceneSystems()
        {
            GameObject systems = GameObject.Find("Playtest Scene Systems");
            if (systems == null)
            {
                systems = new GameObject("Playtest Scene Systems");
                Undo.RegisterCreatedObjectUndo(systems, "Create Playtest scene systems");
            }

            GetOrAdd<PlaytestEscapeUI>(systems);
            GetOrAdd<PlaytestSceneAtmosphere>(systems);

            PlaytestFirstPersonController player =
                Object.FindAnyObjectByType<PlaytestFirstPersonController>();
            if (player == null)
            {
                Debug.LogError("Playtest player controller was not found.");
            }
            else
            {
                GetOrAdd<PlaytestPlayerSafety>(player.gameObject);
            }

            Transform exit = FindSceneTransform("EXIT");
            if (exit == null)
            {
                Debug.LogError("EXIT room was not found; escape trigger was not created.");
                return;
            }

            Transform existingTrigger = exit.Find("Escape Trigger");
            if (existingTrigger != null)
            {
                Undo.DestroyObjectImmediate(existingTrigger.gameObject);
            }

            GameObject trigger = new GameObject("Escape Trigger");
            Undo.RegisterCreatedObjectUndo(trigger, "Create Playtest escape trigger");
            trigger.transform.SetParent(exit, false);
            trigger.transform.localPosition = new Vector3(0f, 1.75f, 0f);
            BoxCollider collider = trigger.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(4.5f, 3.25f, 4.5f);
            trigger.AddComponent<PlaytestExitZone>();
        }

        private static void ConfigureSceneRendering()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.42f, 0.45f, 0.46f);
            RenderSettings.fogDensity = 0.018f;

            Camera playerCamera = Camera.main;
            if (playerCamera != null && playerCamera.farClipPlane > 60f)
            {
                playerCamera.farClipPlane = 60f;
            }
        }

        private static Transform FindSceneTransform(string name)
        {
            GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
            foreach (GameObject root in roots)
            {
                Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
                foreach (Transform candidate in transforms)
                {
                    if (candidate.name == name)
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        private static T GetOrAdd<T>(GameObject gameObject) where T : Component
        {
            T component = gameObject.GetComponent<T>();
            if (component == null)
            {
                component = Undo.AddComponent<T>(gameObject);
            }

            return component;
        }
    }
}
#endif
