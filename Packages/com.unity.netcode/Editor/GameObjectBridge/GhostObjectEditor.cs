using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.UIElements;

namespace Unity.Netcode.Editor
{
    /*
     GhostAuthoring is meant as a baking interface. You setup stuff and then it's baked. It's not meant to exist at runtime
     Reusing it for GhostObject would be diverging its main use.
     We DO want a common set of editor time GUI scripts to edit a ghost and configure it. But even then, some configurations wouldn't apply for runtime GameObjects.
     Having separate Monobehaviours for the two seem to make sense.
     Plus it allows more flexibility if we want to have a special GUI for the GO, it could be for the whole GO.
     */

    [CustomEditor(typeof(GhostObject))]
    [CanEditMultipleObjects]
    internal class GhostObjectEditor : BaseGhostAuthoringComponentEditor<GhostObjectEditor, GhostObject>
    {
        internal const string k_ReplicateRigidbodyToggleName = "Rigidbody Replication";
        internal const string k_ReplicateRigidbodyToggleTooltip = "Adds Rigidbody replication/prediction support to this component.";
        [InitializeOnLoadMethod]
        private static void Init()
        {
            UnityEditor.Editor.finishedDefaultHeaderGUI -= OnGameObjectHeader;
            UnityEditor.Editor.finishedDefaultHeaderGUI += OnGameObjectHeader;
        }

        internal delegate void OnGhostObjectPreRemovalDelegateHandler(GameObject gameObject);
        /// <summary>
        /// Invoked when the GhostObject component is removed.
        /// (Keep this INTERNAL only)
        /// </summary>
        /// <remarks>
        /// This callback is used by NGO to handle removing the GhostBehaviours from a prefab
        /// prior to removing the GhostObject.
        /// </remarks>
        internal static OnGhostObjectPreRemovalDelegateHandler OnGhostObjectPreRemoval;

        internal static void TryAddRemoveTargetMonoBehaviour<T>(bool shouldHave, GameObject go, int targetIndex) where T : MonoBehaviour
        {
            var existingMonoBehaviour = go.GetComponent<T>();
            bool alreadyThere = existingMonoBehaviour != null;
            if (shouldHave && !alreadyThere)
            {
                var newComp = Undo.AddComponent<T>(go);
                var currentIndex = newComp.GetComponentIndex(); // creates the component always under the target index. This way if the user prefab already has a bajillion existing monobehaviours, the ghost and inspection components are not too far away from each other.
                int moveCount = currentIndex - targetIndex - 1;
                Assert.IsTrue(currentIndex > targetIndex);
                for (int i = 0; i < moveCount; i++)
                {
                    UnityEditorInternal.ComponentUtility.MoveComponentUp(newComp);
                }
            }
            else if (!shouldHave && alreadyThere)
            {
                OnGhostObjectPreRemoval?.Invoke(existingMonoBehaviour.gameObject);

                Undo.DestroyObjectImmediate(existingMonoBehaviour);
            }
        }

        // With UseUniformScale there is no PostTransformMatrix on the entity anymore, so a saved override targeting it
        // can no longer map to a baked component and would surface as an invalid-override error in the inspection UI.
        internal static void RemovePostTransformMatrixOverrides(GameObject go)
        {
            var inspection = go.GetComponent<GhostAuthoringInspectionComponent>();
            if (inspection == null)
                return;
            var removedAny = false;
            for (var i = 0; i < inspection.OverrideCount; i++)
            {
                if (!string.Equals(inspection.ComponentOverrides[i].FullTypeName, typeof(Unity.Transforms.PostTransformMatrix).FullName, System.StringComparison.OrdinalIgnoreCase))
                    continue;
                inspection.RemoveComponentOverrideByIndex(i);
                removedAny = true;
                i--;
            }
            if (removedAny)
            {
                GhostAuthoringInspectionComponent.forceSave = true;
                Debug.Log($"Removed the 'PostTransformMatrix' component override(s) on '{go.name}' because 'Uniform Scale' was enabled and the component no longer exists on this ghost. Disabling 'Uniform Scale' restores the default (3D scale replication); re-add an override if you had customized it.");
            }
        }

        static void OnGameObjectHeader(UnityEditor.Editor editor)
        {
#if EXPERIMENTAL_GHOST_WORKFLOW
            if (!(editor.target is GameObject target))
                return;

            // WIP notes:
            // To determine whether we're in the prefab view (prefab stage, happens when you click the prefab to edit it) or in the scene view, we can use the following
            // var prefabStage = UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(target);
            // if (prefabStage != null && prefabStage.prefabContentsRoot == target)
            //     return;
            // And to know if this is a prefab or not, we can use the following
            // if (PrefabUtility.IsPartOfPrefabAsset(target))
            //     return;
            var ghostObject = target.GetComponent<GhostObject>();
            bool isNetworked = ghostObject != null;
            GUILayout.BeginHorizontal();
            GUILayout.Label(LegacyHierarchyDrawer.GhostIcon, GUILayout.MaxHeight(16));
            isNetworked = GUILayout.Toggle(isNetworked, "Network");
            GUILayout.EndHorizontal();

            TryAddRemoveTargetMonoBehaviour<GhostObject>(isNetworked, target, 0);

            if (isNetworked)
            {
                // ghostObject.hideFlags |= HideFlags.HideInInspector; // TODO-release can hide the actual component and have the UI in the GO header directly
                // TODO-release we can expand on this here and add a nice UI for configuring your GameObject's replication. We should make sure to allow multi editing.
            }

            // TODO-release, move GhostObject's configuration UI out of the per monobehaviour logic and into the header, as a dropdown
#endif
        }

        protected override void OnInit()
        {
            Undo.undoRedoEvent += OnUndoRedoEvent;
            foreach (var t in targets)
            {
                var go = (GhostObject)t;
                if (!go.HadRigidbodyInitialized)
                {
                    go.HadRigidbody = go.GetComponent<Rigidbody>();
                    go.HadRigidbodyInitialized = true;
                }
            }
        }

        void OnDisable()
        {
            Undo.undoRedoEvent -= OnUndoRedoEvent;
        }

        /// <summary>
        /// Watch for an undo event that was made by <see cref="TrackAsUndoGroup"/>.
        /// If we see one, force a rebuild of the editor.
        /// </summary>
        private void OnUndoRedoEvent(in UndoRedoInfo info)
        {
            if (info.undoName == k_ToggleUndoName)
            {
                ActiveEditorTracker.sharedTracker.ForceRebuild();
            }
        }

        public override VisualElement CreateInspectorGUI()
        {
            SyncGhostRigidbodies();
            return GhostObjectInspector.Create(this);
        }

        void SyncGhostRigidbodies()
        {
            foreach (var t in targets)
            {
                var monoBehaviourTarget = (GhostObject)t;
                var existingMonoBehaviour = monoBehaviourTarget.GetComponent<GhostRigidbody>();
                var hasExisting = existingMonoBehaviour != null;
                if (monoBehaviourTarget.GetComponent<Rigidbody>())
                {
                    if (!monoBehaviourTarget.HadRigidbody && !hasExisting &&
                        IsPrefabEditable(monoBehaviourTarget.gameObject))
                    {
                        monoBehaviourTarget.HadRigidbody = true;
                        TrackAsUndoGroup(() =>
                        {
                            var created = Undo.AddComponent<GhostRigidbody>(monoBehaviourTarget.gameObject);
                            created.hideFlags = HideFlags.HideInInspector;
                        });
                    }

                    // Ensure that any manually added component is hidden.
                    if (hasExisting && existingMonoBehaviour.hideFlags != HideFlags.HideInInspector)
                    {
                        existingMonoBehaviour.hideFlags = HideFlags.HideInInspector;
                    }
                }
                else
                {
                    if (hasExisting && IsPrefabEditable(monoBehaviourTarget.gameObject))
                    {
                        TrackAsUndoGroup(() =>
                        {
                            Undo.DestroyObjectImmediate(existingMonoBehaviour);
                        });
                    }
                    monoBehaviourTarget.HadRigidbody = false;
                }
            }
        }

        internal void SetRigidbodyReplication(bool isEnabling)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(k_ToggleUndoName);
            var group = Undo.GetCurrentGroup();
            foreach (var t in targets)
            {
                var monoBehaviourTarget = t as GhostObject;
                // Safety check, this shouldn't be possible
                if (monoBehaviourTarget == null)
                {
                    return;
                }

                var existing = monoBehaviourTarget.GetComponent<GhostRigidbody>();
                var hasExisting = existing != null;

                if (isEnabling && !hasExisting)
                {
                    monoBehaviourTarget.HadRigidbody = true;
                    var created = Undo.AddComponent<GhostRigidbody>(monoBehaviourTarget.gameObject);
                    created.hideFlags = HideFlags.HideInInspector;
                }
                else if (!isEnabling && hasExisting)
                {
                    Undo.DestroyObjectImmediate(existing);
                }

                // The UI of the inspector is automatically rebuilt whenever adding or removing components.
                // However, because we're removing a hidden component, this rebuild isn't triggered.
                // The GhostAuthoringInspectionComponentEditor relies on that rebuild whenever the components list changes.
                // Therefore, we need to force rebuild the editor.
                ActiveEditorTracker.sharedTracker.ForceRebuild();
            }
            Undo.CollapseUndoOperations(group);
        }

        /// <summary>
        /// The name to track if an undo or redo action came from this inspector.
        /// Allows us to correctly force rebuild the editor due to the hidden component.
        /// </summary>
        private const string k_ToggleUndoName = "Toggle Rigidbody Replication";

        /// <summary>
        /// Wrap the given action into a named undo group.
        /// This lets us watch for only this toggle and force rebuild the inspector on undo/redo.
        /// </summary>
        private void TrackAsUndoGroup(Action undoAction)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(k_ToggleUndoName);
            var group = Undo.GetCurrentGroup();
            undoAction();
            Undo.CollapseUndoOperations(group);
        }
    }
}
