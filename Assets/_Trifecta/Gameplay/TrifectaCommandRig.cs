using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Trifecta.Core.Data;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class TrifectaCommandRig : MonoBehaviour
    {
        [Header("Core References")]
        public Camera mainCamera;
        public SectorHeightmapFoundation worldFoundation;
        public StructurePlacementSpawner spawner;
        public SettlerController activeSettler;
        public BuildGhostPreview buildGhost;

        [Header("RTS Camera Settings")]
        public Vector3 rtsFocusPoint = new Vector3(400f, 28f, 1600f);
        public float rtsHeight = 65f;
        public float rtsPitch = 52f;
        public float rtsYaw = 0f;
        public float minPitch = 20f;
        public float maxPitch = 82f;
        public float panSpeed = 30f;
        public float dragPanSensitivity = 0.065f;
        public float rotateSensitivity = 0.20f;
        public float zoomSpeed = 36f;
        public float minZoomHeight = 16f;
        public float maxZoomHeight = 620f;

        [Header("Build Mode Defaults")]
        public bool buildModeEnabled = false;
        public Vector3 structureHalfExtents = new Vector3(4f, 2f, 4f);
        public StructureCategory structureCategory = StructureCategory.Shelter;
        public TechTier structureTier = TechTier.Tier1_BronzeSalvage;
        public FactionId structureFaction = FactionId.Player;
        public float structureMaxHp = 250f;
        public string ownerPlayerId = "local_player";
        public float placementYaw = 0f;

        private bool _isInRtsMode = true;
        private StructureBridge _selectedStructure;
        private bool _leftDragActive;
        private bool _rightDragActive;
        private Vector2 _leftDownPos;
        private Vector2 _rightDownPos;
        private const float DragThresholdPx = 8f;

        public bool IsInRtsMode => _isInRtsMode;
        public StructureBridge SelectedStructure => _selectedStructure;
        public string BuildStatusMessage => buildGhost != null ? buildGhost.StatusMessage : string.Empty;
        public bool BuildGhostIsValid => buildGhost != null && buildGhost.IsValid;

        public static event Action<string, Color> OnRigNotification;

        private static readonly StructureCategory[] BuildPalette =
        {
            StructureCategory.Shelter,
            StructureCategory.DefenseWall,
            StructureCategory.CoverBarrier,
            StructureCategory.Factory,
            StructureCategory.ResearchLab,
            StructureCategory.SupplyDepot,
            StructureCategory.BunkerTunnelSeal,
            StructureCategory.OrbitalUplink
        };

        private void Awake()
        {
            if (mainCamera == null)
                mainCamera = Camera.main;
            if (worldFoundation == null)
                worldFoundation = FindAnyObjectByType<SectorHeightmapFoundation>();
            if (spawner == null)
                spawner = FindAnyObjectByType<StructurePlacementSpawner>();
            if (activeSettler == null)
                activeSettler = FindAnyObjectByType<SettlerController>();
            if (buildGhost == null)
                buildGhost = GetComponent<BuildGhostPreview>();
            if (buildGhost == null)
                buildGhost = gameObject.AddComponent<BuildGhostPreview>();
        }

        private void Start()
        {
            if (activeSettler != null && activeSettler.autoPossessOnStart)
                EnterPossessionMode();
            else
                EnterRtsMode();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || mouse == null)
                return;

            if (kb.tabKey.wasPressedThisFrame)
            {
                if (_isInRtsMode)
                    EnterPossessionMode();
                else
                    EnterRtsMode();
            }

            if (kb.f1Key.wasPressedThisFrame)
                EnterRtsMode();
            else if (kb.f2Key.wasPressedThisFrame)
                EnterFirstPersonMode();
            else if (kb.f3Key.wasPressedThisFrame)
                EnterThirdPersonMode();
            else if (kb.vKey.wasPressedThisFrame && _isInRtsMode)
                EnterPossessionMode();

            // Global quick save / load hotkeys
            if (kb.f5Key.wasPressedThisFrame && SettlementPersistenceManager.Instance != null)
                SettlementPersistenceManager.Instance.SaveSettlement(out _);
            if (kb.f9Key.wasPressedThisFrame && SettlementPersistenceManager.Instance != null)
                SettlementPersistenceManager.Instance.LoadSettlement(out _);

            if (_isInRtsMode)
            {
                UpdateRtsCamera(kb, mouse);
                UpdateRtsClicks(kb, mouse);
            }
            else if (buildGhost != null && buildGhost.IsVisible)
            {
                buildGhost.Hide();
            }
        }

        public void EnterRtsMode()
        {
            _isInRtsMode = true;

            if (activeSettler != null)
                activeSettler.SetPossessed(false, mainCamera);

            if (worldFoundation != null && rtsFocusPoint == Vector3.zero)
            {
                Vector2 apron = worldFoundation.apronNormalizedCenter;
                Vector3 size = worldFoundation.targetTerrain != null
                    ? worldFoundation.targetTerrain.terrainData.size
                    : new Vector3(2000f, 120f, 2000f);

                rtsFocusPoint = new Vector3(
                    apron.x * size.x,
                    worldFoundation.SampleHeightAtWorld(new Vector3(apron.x * size.x, 0f, apron.y * size.z)),
                    apron.y * size.z
                );
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (mainCamera != null)
                mainCamera.fieldOfView = 60f;
            ApplyRtsCameraTransform();
        }

        public void EnterFirstPersonMode()
        {
            if (activeSettler != null)
                activeSettler.viewMode = CameraViewMode.FirstPerson;
            EnterPossessionMode();
        }

        public void EnterThirdPersonMode()
        {
            if (activeSettler != null)
                activeSettler.viewMode = CameraViewMode.ThirdPerson;
            EnterPossessionMode();
        }

        public void EnterPossessionMode()
        {
            if (activeSettler == null || mainCamera == null)
                return;

            _isInRtsMode = false;
            buildModeEnabled = false;
            if (buildGhost != null)
                buildGhost.Hide();
            activeSettler.SetPossessed(true, mainCamera);
        }

        public void ToggleBuildMode()
        {
            buildModeEnabled = !buildModeEnabled;
            if (buildModeEnabled)
            {
                _leftDragActive = false;
                if (RtsUnitSelector.Instance != null)
                    RtsUnitSelector.Instance.CancelBoxSelect();
            }
            else if (buildGhost != null)
            {
                buildGhost.Hide();
            }
        }

        public void SetBuildCategory(StructureCategory category)
        {
            structureCategory = category;
            ApplyPresetFootprint(category);
            buildModeEnabled = true;
        }

        public void CycleBuildCategory(int direction)
        {
            int idx = Array.IndexOf(BuildPalette, structureCategory);
            if (idx < 0) idx = 0;
            idx = (idx + direction + BuildPalette.Length) % BuildPalette.Length;
            SetBuildCategory(BuildPalette[idx]);
        }

        public void CycleBuildTier(int direction)
        {
            int next = Mathf.Clamp((int)structureTier + direction, 1, 4);
            structureTier = (TechTier)next;
            structureMaxHp = 200f * next;
        }

        private void ApplyPresetFootprint(StructureCategory category)
        {
            switch (category)
            {
                case StructureCategory.DefenseWall:
                    structureHalfExtents = new Vector3(6f, 2.5f, 1.2f);
                    break;
                case StructureCategory.CoverBarrier:
                    structureHalfExtents = new Vector3(3f, 0.9f, 0.8f);
                    break;
                case StructureCategory.Factory:
                case StructureCategory.OrbitalUplink:
                    structureHalfExtents = new Vector3(6f, 3.2f, 6f);
                    break;
                case StructureCategory.BunkerTunnelSeal:
                    structureHalfExtents = new Vector3(4.5f, 3f, 2f);
                    break;
                case StructureCategory.ResearchLab:
                case StructureCategory.SupplyDepot:
                case StructureCategory.Shelter:
                default:
                    structureHalfExtents = new Vector3(4f, 2f, 4f);
                    break;
            }
        }

        private void UpdateRtsCamera(Keyboard kb, Mouse mouse)
        {
            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            Vector2 mouseDelta = mouse.delta.ReadValue();

            // Hold Alt + Left Mouse Button OR Right Mouse Drag (>8px) to rotate/orbit the camera
            bool altHeld = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
            bool rmbOrbit = _rightDragActive && mouse.rightButton.isPressed && Vector2.Distance(mouse.position.ReadValue(), _rightDownPos) > DragThresholdPx;
            if (!buildModeEnabled && !pointerOverUi && ((altHeld && mouse.leftButton.isPressed) || rmbOrbit))
            {
                rtsYaw += mouseDelta.x * rotateSensitivity;
                rtsPitch = Mathf.Clamp(rtsPitch - mouseDelta.y * rotateSensitivity, minPitch, maxPitch);
            }

            // Camera rotate with Q/E when NOT in build mode
            if (!buildModeEnabled)
            {
                if (kb.qKey.isPressed) rtsYaw -= 65f * Time.deltaTime;
                if (kb.eKey.isPressed) rtsYaw += 65f * Time.deltaTime;
            }

            Quaternion yawRot = Quaternion.Euler(0f, rtsYaw, 0f);
            Vector3 forward = yawRot * Vector3.forward;
            Vector3 right = yawRot * Vector3.right;

            if (mouse.middleButton.isPressed)
            {
                float heightScale = Mathf.Max(0.25f, rtsHeight / 65f);
                rtsFocusPoint -= (right * mouseDelta.x + forward * mouseDelta.y) * (dragPanSensitivity * heightScale);
            }

            Vector3 move = Vector3.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.z += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.z -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;

            float sprintMult = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) ? 2.2f : 1f;
            if (move.sqrMagnitude > 0.01f)
            {
                move.Normalize();
                rtsFocusPoint += (right * move.x + forward * move.z) * (panSpeed * sprintMult * Time.deltaTime);
            }

            if (!pointerOverUi)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    rtsHeight = Mathf.Clamp(rtsHeight - Mathf.Sign(scrollY) * zoomSpeed * 0.25f, minZoomHeight, maxZoomHeight);
                }
            }

            ClampFocusToTerrain();

            if (worldFoundation != null)
                rtsFocusPoint.y = worldFoundation.SampleHeightAtWorld(rtsFocusPoint);

            ApplyRtsCameraTransform();
        }

        private void ClampFocusToTerrain()
        {
            if (worldFoundation == null || worldFoundation.targetTerrain == null) return;
            Terrain t = worldFoundation.targetTerrain;
            Vector3 origin = t.transform.position;
            Vector3 size = t.terrainData.size;
            rtsFocusPoint.x = Mathf.Clamp(rtsFocusPoint.x, origin.x + 10f, origin.x + size.x - 10f);
            rtsFocusPoint.z = Mathf.Clamp(rtsFocusPoint.z, origin.z + 10f, origin.z + size.z - 10f);
        }

        private void ApplyRtsCameraTransform()
        {
            if (mainCamera == null)
                return;

            Quaternion rot = Quaternion.Euler(rtsPitch, rtsYaw, 0f);
            Vector3 offset = rot * new Vector3(0f, 0f, -rtsHeight);
            mainCamera.transform.position = rtsFocusPoint + offset;
            mainCamera.transform.rotation = rot;
        }

        private void UpdateRtsClicks(Keyboard kb, Mouse mouse)
        {
            if (kb.bKey.wasPressedThisFrame)
                ToggleBuildMode();

            if (kb.leftBracketKey.wasPressedThisFrame)
                CycleBuildCategory(-1);
            if (kb.rightBracketKey.wasPressedThisFrame)
                CycleBuildCategory(1);

            if (kb.minusKey.wasPressedThisFrame)
                CycleBuildTier(-1);
            if (kb.equalsKey.wasPressedThisFrame)
                CycleBuildTier(1);

            if (buildModeEnabled)
            {
                if (kb.qKey.wasPressedThisFrame)
                    placementYaw -= 45f;
                if (kb.eKey.wasPressedThisFrame)
                    placementYaw += 45f;
            }

            if (kb.rKey.wasPressedThisFrame && _selectedStructure != null && SettlementEconomyManager.Instance != null)
                SettlementEconomyManager.Instance.TryRepairStructure(_selectedStructure, 75f, out _);

            if (kb.hKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
                RtsUnitSelector.Instance.OrderReturnToBase();

            if (kb.uKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
                RtsUnitSelector.Instance.ReleaseSelectedPrisoners();

            if (kb.pKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
                RtsUnitSelector.Instance.OrderSendPrisonersToBase();

            if (kb.mKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
                RtsUnitSelector.Instance.OrderMineGroundHere();

            if (kb.nKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
                RtsUnitSelector.Instance.OrderDigTrenchHere();

            if (kb.cKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
            {
                var next = RtsUnitSelector.Instance.activeOrderMode == RtsOrderMode.CircleSelect
                    ? RtsOrderMode.BoxSelect
                    : RtsOrderMode.CircleSelect;
                RtsUnitSelector.Instance.SetOrderMode(next);
            }

            // Planetary Annihilation-style 1-9 RTS command hotkeys
            if (!buildModeEnabled && RtsUnitSelector.Instance != null)
            {
                var sel = RtsUnitSelector.Instance;
                if (kb.digit1Key.wasPressedThisFrame) sel.SetOrderMode(RtsOrderMode.BoxSelect);
                else if (kb.digit2Key.wasPressedThisFrame) sel.SetOrderMode(RtsOrderMode.CircleSelect);
                else if (kb.digit3Key.wasPressedThisFrame) sel.SetOrderMode(RtsOrderMode.AttackArea);
                else if (kb.digit4Key.wasPressedThisFrame) sel.OrderFollowCommander(activeSettler);
                else if (kb.digit5Key.wasPressedThisFrame) sel.SetOrderMode(RtsOrderMode.MineArea);
                else if (kb.digit6Key.wasPressedThisFrame) sel.SetOrderMode(RtsOrderMode.MoveArea);
                else if (kb.digit7Key.wasPressedThisFrame) sel.IssuePatrolOrder(rtsFocusPoint);
                else if (kb.digit8Key.wasPressedThisFrame) sel.OrderReturnToBase();
                else if (kb.digit9Key.wasPressedThisFrame) sel.OrderDigTrenchHere();
            }

            if (mainCamera == null)
                return;

            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool altHeld = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
            bool shiftHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            Vector2 pointerPos = mouse.position.ReadValue();
            Ray ray = mainCamera.ScreenPointToRay(pointerPos);

            // Live green/red ghost preview while Build Mode is active
            if (buildModeEnabled && spawner != null && buildGhost != null && !pointerOverUi)
            {
                if (TryRaycastWorld(ray, out Vector3 previewPoint))
                {
                    buildGhost.UpdatePreview(
                        spawner,
                        previewPoint,
                        placementYaw,
                        structureHalfExtents,
                        structureCategory,
                        structureTier);
                }
                else
                {
                    buildGhost.Hide();
                }
            }
            else if (buildGhost != null && buildGhost.IsVisible)
            {
                buildGhost.Hide();
            }

            // Escape closes any open RTS context order menu
            if (kb.escapeKey.wasPressedThisFrame && RtsUnitSelector.Instance != null)
                RtsUnitSelector.Instance.CloseContextMenu();

            // Left mouse handling: Build placement OR RTS unit click/box selection
            if (!pointerOverUi && mouse.leftButton.wasPressedThisFrame && !altHeld)
            {
                if (RtsUnitSelector.Instance != null)
                    RtsUnitSelector.Instance.CloseContextMenu();
                if (buildModeEnabled && spawner != null)
                {
                    if (TryRaycastWorld(ray, out Vector3 hitPoint))
                    {
                        if (spawner.TrySpawnStructure(
                            hitPoint,
                            placementYaw,
                            structureHalfExtents,
                            structureCategory,
                            structureTier,
                            structureFaction,
                            structureMaxHp,
                            ownerPlayerId,
                            out StructureBridge bridge,
                            out string reason))
                        {
                            _selectedStructure = bridge;
                            OnRigNotification?.Invoke($"Placed {bridge.name} ({structureTier})", new Color(0.45f, 0.92f, 0.6f));
                        }
                        else
                        {
                            OnRigNotification?.Invoke($"Build blocked: {reason}", new Color(1f, 0.42f, 0.35f));
                        }
                    }
                }
                else
                {
                    _leftDragActive = true;
                    _leftDownPos = pointerPos;
                }
            }

            if (_leftDragActive && !buildModeEnabled)
            {
                RtsUnitSelector sel = RtsUnitSelector.Instance;
                bool useCircle = sel != null && sel.activeOrderMode != RtsOrderMode.BoxSelect;

                if (mouse.leftButton.isPressed && Vector2.Distance(pointerPos, _leftDownPos) > DragThresholdPx)
                {
                    if (useCircle)
                    {
                        if (!sel.IsCircleDragging && TryRaycastWorld(_leftDownPos, out Vector3 center))
                            sel.BeginCircleDrag(center);
                        if (sel.IsCircleDragging && TryRaycastWorld(pointerPos, out Vector3 edge))
                            sel.UpdateCircleDrag(edge);
                    }
                    else if (sel != null)
                    {
                        if (!sel.IsBoxSelecting)
                            sel.BeginBoxSelect(_leftDownPos);
                        sel.UpdateBoxSelect(pointerPos);
                    }
                }

                if (mouse.leftButton.wasReleasedThisFrame)
                {
                    _leftDragActive = false;
                    if (sel != null && sel.IsCircleDragging)
                    {
                        sel.EndCircleDrag(shiftHeld, worldFoundation);
                        _selectedStructure = null;
                    }
                    else if (sel != null && sel.IsBoxSelecting)
                    {
                        sel.EndBoxSelect(mainCamera, shiftHeld);
                        _selectedStructure = null;
                    }
                    else
                    {
                        bool selectedUnit = sel != null && sel.SelectUnderRay(ray, shiftHeld);
                        if (!selectedUnit && Physics.Raycast(ray, out RaycastHit selectHit, 2500f))
                            _selectedStructure = selectHit.collider.GetComponentInParent<StructureBridge>();
                        else if (selectedUnit)
                            _selectedStructure = null;
                    }
                }
            }

            // Right mouse click vs drag-orbit
            if (!pointerOverUi && mouse.rightButton.wasPressedThisFrame)
            {
                _rightDragActive = true;
                _rightDownPos = pointerPos;
            }

            if (_rightDragActive && mouse.rightButton.wasReleasedThisFrame)
            {
                _rightDragActive = false;
                if (Vector2.Distance(pointerPos, _rightDownPos) <= DragThresholdPx)
                {
                    if (RtsUnitSelector.Instance != null)
                    {
                        bool ctrlHeld = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
                        if (ctrlHeld)
                            RtsUnitSelector.Instance.OpenContextOrderAtRay(ray, pointerPos, worldFoundation, forcePatrol: shiftHeld);
                        else
                            RtsUnitSelector.Instance.IssueContextOrder(ray, worldFoundation);
                    }
                    else if (activeSettler != null && TryRaycastWorld(ray, out Vector3 hitPoint))
                    {
                        activeSettler.IssueMoveTo(hitPoint);
                    }
                }
            }
        }

        private bool TryRaycastWorld(Vector2 screenPos, out Vector3 hitPoint)
        {
            if (mainCamera == null)
            {
                hitPoint = Vector3.zero;
                return false;
            }
            return TryRaycastWorld(mainCamera.ScreenPointToRay(screenPos), out hitPoint);
        }

        private bool TryRaycastWorld(Ray ray, out Vector3 hitPoint)
        {
            if (Physics.Raycast(ray, out RaycastHit hit, 2500f))
            {
                hitPoint = hit.point;
                return true;
            }

            if (worldFoundation != null)
            {
                float approxY = worldFoundation.SampleHeightAtWorld(ray.origin + ray.direction * 100f);
                Plane fallbackPlane = new Plane(Vector3.up, new Vector3(0f, approxY, 0f));
                if (fallbackPlane.Raycast(ray, out float enter))
                {
                    hitPoint = ray.GetPoint(enter);
                    return true;
                }
            }

            hitPoint = Vector3.zero;
            return false;
        }
    }
}