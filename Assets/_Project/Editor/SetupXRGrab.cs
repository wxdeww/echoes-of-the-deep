using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Bathyscaphe.Editor
{
    public static class SetupXRGrab
    {
        [MenuItem("Tools/Setup XR Grab Mechanics")]
        public static void Execute()
        {
            string scenePath = "Assets/_Project/Scenes/00_Core.unity";
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // 1. Check XR Interaction Manager
            var interactionManagers = UnityEngine.Object.FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None);
            Debug.Log($"[SetupXRGrab] Found {interactionManagers.Length} XRInteractionManager(s) in scene.");

            // 2. Load Input Actions asset and find sub-assets
            string inputActionsPath = "Assets/Samples/XR Interaction Toolkit/3.3.2/Starter Assets/XRI Default Input Actions.inputactions";
            var allActionObjects = AssetDatabase.LoadAllAssetsAtPath(inputActionsPath);
            Debug.Log($"[SetupXRGrab] Loaded {allActionObjects.Length} sub-assets from {inputActionsPath}");

            InputActionReference FindActionRef(string mapName, string actionName)
            {
                foreach (var obj in allActionObjects)
                {
                    if (obj is InputActionReference actionRef && actionRef.action != null)
                    {
                        if (string.Equals(actionRef.action.actionMap?.name, mapName, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(actionRef.action.name, actionName, StringComparison.OrdinalIgnoreCase))
                        {
                            return actionRef;
                        }
                    }
                }
                Debug.LogWarning($"[SetupXRGrab] Could not find InputActionReference for {mapName}/{actionName}");
                return null;
            }

            var leftSelectRef = FindActionRef("XRI Left Interaction", "Select");
            var leftSelectValueRef = FindActionRef("XRI Left Interaction", "Select Value");
            var leftActivateRef = FindActionRef("XRI Left Interaction", "Activate");
            var leftActivateValueRef = FindActionRef("XRI Left Interaction", "Activate Value");

            var rightSelectRef = FindActionRef("XRI Right Interaction", "Select");
            var rightSelectValueRef = FindActionRef("XRI Right Interaction", "Select Value");
            var rightActivateRef = FindActionRef("XRI Right Interaction", "Activate");
            var rightActivateValueRef = FindActionRef("XRI Right Interaction", "Activate Value");

            Debug.Log($"[SetupXRGrab] Left Select: {leftSelectRef?.name}, Right Select: {rightSelectRef?.name}");

            // 3. Find Left Hand and Right Hand
            var leftHandGO = GameObject.Find("Left Hand");
            var rightHandGO = GameObject.Find("Right Hand");

            if (leftHandGO == null || rightHandGO == null)
            {
                Debug.LogError("[SetupXRGrab] Left Hand or Right Hand GameObject not found in scene!");
                return;
            }

            SetupHand(leftHandGO, InteractorHandedness.Left, leftSelectRef, leftSelectValueRef, leftActivateRef, leftActivateValueRef);
            SetupHand(rightHandGO, InteractorHandedness.Right, rightSelectRef, rightSelectValueRef, rightActivateRef, rightActivateValueRef);

            // 4. Verify Hand Models have no colliders
            VerifyNoColliders(leftHandGO);
            VerifyNoColliders(rightHandGO);

            // 5. Create TestGrabbableCube
            SetupTestCube();

            // 6. Save Scene
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[SetupXRGrab] Successfully configured Grab mechanics and saved 00_Core.unity!");
        }

        private static void SetupHand(GameObject handGO, InteractorHandedness handedness,
            InputActionReference selectRef, InputActionReference selectValRef,
            InputActionReference activateRef, InputActionReference activateValRef)
        {
            // Direct Interactor component
            var directInteractor = handGO.GetComponent<XRDirectInteractor>();
            if (directInteractor == null)
            {
                directInteractor = handGO.AddComponent<XRDirectInteractor>();
            }

            // SphereCollider Trigger
            var sphereCollider = handGO.GetComponent<SphereCollider>();
            if (sphereCollider == null)
            {
                sphereCollider = handGO.AddComponent<SphereCollider>();
            }
            sphereCollider.isTrigger = true;
            sphereCollider.radius = 0.09f;
            sphereCollider.center = new Vector3(0f, 0f, 0.04f);

            // Attach Transform GameObject
            Transform attachTransform = handGO.transform.Find("Attach");
            if (attachTransform == null)
            {
                var attachGO = new GameObject("Attach");
                attachTransform = attachGO.transform;
                attachTransform.SetParent(handGO.transform, false);
                attachTransform.localPosition = new Vector3(0f, 0f, 0.04f);
                attachTransform.localRotation = Quaternion.identity;
                attachTransform.localScale = Vector3.one;
            }

            // Configure SerializedObject for XRDirectInteractor
            var so = new SerializedObject(directInteractor);
            so.Update();

            var handednessProp = so.FindProperty("m_Handedness");
            if (handednessProp != null)
                handednessProp.intValue = (int)handedness;

            var attachProp = so.FindProperty("m_AttachTransform");
            if (attachProp != null)
                attachProp.objectReferenceValue = attachTransform;

            var accuracyProp = so.FindProperty("m_ImproveAccuracyWithSphereCollider");
            if (accuracyProp != null)
                accuracyProp.boolValue = true;

            // Configure Select Input
            var selectProp = so.FindProperty("m_SelectInput");
            if (selectProp != null)
            {
                var modeProp = selectProp.FindPropertyRelative("m_InputSourceMode");
                if (modeProp != null) modeProp.intValue = 2; // InputActionReference

                var perfProp = selectProp.FindPropertyRelative("m_InputActionReferencePerformed");
                if (perfProp != null && selectRef != null) perfProp.objectReferenceValue = selectRef;

                var valProp = selectProp.FindPropertyRelative("m_InputActionReferenceValue");
                if (valProp != null && selectValRef != null) valProp.objectReferenceValue = selectValRef;
            }

            // Configure Activate Input
            var activateProp = so.FindProperty("m_ActivateInput");
            if (activateProp != null)
            {
                var modeProp = activateProp.FindPropertyRelative("m_InputSourceMode");
                if (modeProp != null) modeProp.intValue = 2; // InputActionReference

                var perfProp = activateProp.FindPropertyRelative("m_InputActionReferencePerformed");
                if (perfProp != null && activateRef != null) perfProp.objectReferenceValue = activateRef;

                var valProp = activateProp.FindPropertyRelative("m_InputActionReferenceValue");
                if (valProp != null && activateValRef != null) valProp.objectReferenceValue = activateValRef;
            }

            so.ApplyModifiedProperties();
            Debug.Log($"[SetupXRGrab] Successfully configured XRDirectInteractor on {handGO.name} (Handedness: {handedness})");
        }

        private static void VerifyNoColliders(GameObject handGO)
        {
            var colliders = handGO.GetComponentsInChildren<Collider>(true);
            foreach (var col in colliders)
            {
                if (col.gameObject == handGO && col is SphereCollider sc && sc.isTrigger)
                {
                    // This is our interaction trigger, allowed!
                    continue;
                }
                Debug.LogWarning($"[SetupXRGrab] Found non-trigger or extra collider on child {col.gameObject.name}: {col.GetType().Name}, isTrigger={col.isTrigger}. Disabling to prevent interaction blocking.");
                col.enabled = false;
            }
        }

        private static void SetupTestCube()
        {
            var cube = GameObject.Find("TestGrabbableCube");
            if (cube == null)
            {
                cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "TestGrabbableCube";
            }

            cube.transform.position = new Vector3(0f, 0.40f, 0.65f);
            cube.transform.rotation = Quaternion.identity;
            cube.transform.localScale = new Vector3(0.12f, 0.12f, 0.12f);

            var rb = cube.GetComponent<Rigidbody>();
            if (rb == null) rb = cube.AddComponent<Rigidbody>();
            rb.mass = 1f;
            rb.useGravity = false; // Floating for immediate accessibility in VR test
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            var col = cube.GetComponent<BoxCollider>();
            if (col == null) col = cube.AddComponent<BoxCollider>();
            col.isTrigger = false;

            var grab = cube.GetComponent<XRGrabInteractable>();
            if (grab == null) grab = cube.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = true;

            Debug.Log("[SetupXRGrab] TestGrabbableCube configured successfully at position " + cube.transform.position);
        }
    }
}
