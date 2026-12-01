using SCTelemetry.UI;
using SCTelemetry.UI.Dashboard;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.Core.Editor
{
    public static class TelemetrySceneSetup
    {
        private const string PanelSettingsPath = "Assets/UI Toolkit/PanelSettings.asset";
        private const string DashboardUxmlPath = "Assets/UI Toolkit/Dashboard/Dashboard.uxml";

        [MenuItem("SC Telemetry/Crear Telemetry Hub en la escena")]
        public static void CreateHub()
        {
            var hub = Object.FindFirstObjectByType<TelemetryHub>();
            if (hub == null)
            {
                var go = new GameObject("TelemetryHub");
                go.AddComponent<TelemetryHub>();
                go.AddComponent<TelemetryDebugOverlay>();
                Undo.RegisterCreatedObjectUndo(go, "Crear Telemetry Hub");
                hub = go.GetComponent<TelemetryHub>();
            }

            CreateDashboard();
            Selection.activeGameObject = hub.gameObject;
        }

        [MenuItem("SC Telemetry/Rol: Local (solo este PC)", priority = 100)]
        public static void RoleLocal() => SetRole(TelemetryRole.Local);

        [MenuItem("SC Telemetry/Rol: Host (este PC + tablets)", priority = 101)]
        public static void RoleHost() => SetRole(TelemetryRole.Host);

        [MenuItem("SC Telemetry/Rol: Remote (tablet; prueba en el editor)", priority = 102)]
        public static void RoleRemote() => SetRole(TelemetryRole.Remote);

        private static void SetRole(TelemetryRole role)
        {
            var hub = Object.FindFirstObjectByType<TelemetryHub>();
            if (hub == null)
            {
                EditorUtility.DisplayDialog("SC Telemetry", "No hay TelemetryHub en la escena. Usa primero «Crear Telemetry Hub en la escena».", "OK");
                return;
            }
            var so = new SerializedObject(hub);
            so.FindProperty("role").enumValueIndex = (int)role;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(hub);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(hub.gameObject.scene);
            Debug.Log($"[Telemetry] Rol del TelemetryHub: {role}. Guarda la escena.");
            Selection.activeGameObject = hub.gameObject;
        }

        [MenuItem("SC Telemetry/Crear Dashboard en la escena")]
        public static void CreateDashboard()
        {
            var existing = Object.FindFirstObjectByType<DashboardController>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing);
                return;
            }

            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DashboardUxmlPath);
            if (panel == null || uxml == null)
            {
                EditorUtility.DisplayDialog("SC Telemetry",
                    $"No se encuentra {(panel == null ? PanelSettingsPath : DashboardUxmlPath)}.", "OK");
                return;
            }

            var go = new GameObject("Dashboard");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.visualTreeAsset = uxml;
            go.AddComponent<DashboardController>();
            Undo.RegisterCreatedObjectUndo(go, "Crear Dashboard");
            Selection.activeGameObject = go;
        }
    }
}
