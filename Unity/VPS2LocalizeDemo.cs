// Copyright 2022-2026 Niantic.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NianticSpatial.NSDK.AR;
using NianticSpatial.NSDK.AR.PersistentAnchors;
using NianticSpatial.NSDK.AR.Subsystems;
using NianticSpatial.NSDK.AR.XRSubsystems;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARSubsystems;

/// <summary>
/// Manages VPS2 localization and AR spatial content placement.
/// Handles anchor tracking, mesh downloading, and instantiation of spatial objects relative to scanned locations.
/// Integrates with the AI detection system to automatically localize to detected locations.
/// </summary>
public class VPS2LocalizeDemo : MonoBehaviour
{
    [Header("Managers")] 
    [SerializeField] 
    private SitesTargetListManager _sitesTargetListManager;

    [SerializeField] 
    private ARVps2Manager _arVps2Manager;

    [SerializeField] 
    private LocationMeshManager _meshManager;

    [Header("UI")] 
    [SerializeField] 
    private Text _transformerStatusText;
    
    [SerializeField] 
    private Text _anchorStatusText;

    [SerializeField] 
    private GameObject _localizationStatusPanel;

    [SerializeField] 
    private Toggle _downloadMeshToggle;

    [SerializeField] 
    private Image _downloadLoadingIcon;

    [Header("Resources")] 
    [SerializeField] 
    private GameObject _anchorMarkerPrefab;

    [SerializeField] 
    private ArrowIndicator _poiIndicatorArrow;

    // Components and resources for the selected anchor
    private ARPersistentAnchor _anchor;
    private GameObject _refinedMarker;
    private GameObject _coarseMarker;
    private string _anchorPayload;

    // Helpers
    private bool _isAnchorSet;
    private bool _didDownloadMesh;

    [SerializeField]
    private YoloWebcam AIManager;

    [Header("Fountains Area")]

    [SerializeField]
    private AreaObject[] _officeObjects, _gamesObjects, _coffeeObjects;

    [SerializeField]
    private Material gridMaterial;


    private void Awake()
    {
        // Assert managers set
        AssertComponent(_meshManager);
        AssertComponent(_arVps2Manager);
        AssertComponent(_sitesTargetListManager);
        
        // Assert UI set
        AssertComponent(_downloadMeshToggle);
        AssertComponent(_transformerStatusText);
        AssertComponent(_localizationStatusPanel);
        AssertComponent(_downloadLoadingIcon);
    }

    /// <summary>
    /// Assertion for the assignment of a serialized field.
    /// </summary>
    private static void AssertComponent<T>(T component) where T : UnityEngine.Object =>
        Debug.Assert(component != null, $"{nameof(VPS2LocalizeDemo)} missing {component.GetType().Name}!");

    private void OnEnable()
    {
        _downloadMeshToggle.onValueChanged.AddListener(DownloadMesh_OnToggleValueChanged);
        _sitesTargetListManager.OnAnchorButtonPressed +=
            SitesTargetListManager_OnLocationSelected;
    }

    private void OnDisable()
    {
        _downloadMeshToggle.onValueChanged.RemoveListener(DownloadMesh_OnToggleValueChanged);
        _sitesTargetListManager.OnAnchorButtonPressed -=
            SitesTargetListManager_OnLocationSelected;
    }

    private void Start()
    {
        // Reset the UI
        _localizationStatusPanel.SetActive(false);
        _downloadLoadingIcon.enabled = false;
        _downloadMeshToggle.isOn = true;
        _transformerStatusText.text = "VPS2 Tracking State: UNAVAILABLE";
        _anchorStatusText.text = "Anchor Tracking State: NOT TRACKED";
    }

    private void Update()
    {
        if (!_arVps2Manager.TryGetLatestTransformer(out var transformer))
            return;
        
        // Update the localization status label
        _transformerStatusText.text = transformer.TrackingState switch
        {
            Vps2TrackingState.Unavailable => "VPS2 Tracking State: NOT TRACKING",
            Vps2TrackingState.Coarse => "VPS2 Tracking State: COARSE",
            Vps2TrackingState.Precise => "VPS2 Tracking State: PRECISE",
            _ => throw new ArgumentOutOfRangeException()
        };

        // Toggle the appropriate anchor marker based on the tracking state
        ToggleAnchorMarker(transformer.TrackingState);

        if (_isAnchorSet)
        {
            _anchorStatusText.text = _anchor.trackingState switch
            {
                TrackingState.None => $"Anchor Tracking State: NONE\n(Reason: {_anchor.trackingStateReason})",
                TrackingState.Limited => $"Anchor Tracking State: LIMITED\n(Reason: {_anchor.trackingStateReason})",
                TrackingState.Tracking => "Anchor Tracking State: TRACKING",
                _ => throw new ArgumentOutOfRangeException()
            };
            // Enable navigation if the tracking is coarse
            _poiIndicatorArrow.Target = transformer.TrackingState == Vps2TrackingState.Coarse
                ? _anchor.transform
                : null;
        }
    }

    private void OnDestroy()
    {
        if (_refinedMarker != null)
        {
            Destroy(_refinedMarker);
        }

        if (_coarseMarker != null)
        {
            Destroy(_coarseMarker);
        }
    }

    /// <summary>
    /// Handles the event when a location/site is selected from the sites list.
    /// Creates a VPS2 anchor at the selected location and initiates mesh download.
    /// </summary>
    /// <param name="location">The selected location's anchor data</param>
    /// <param name="siteName">The name of the selected site</param>
    public void SitesTargetListManager_OnLocationSelected(
        SitesTargetListManager.AnchorSelectedArgs location, string siteName)
    {
        // Validate that the location has a valid VPS payload
        if (string.IsNullOrEmpty(location.Payload))
        {
            Debug.LogWarning("The selected location does not have a default anchor");
            return;
        }
        
        // Attempt to create and track the VPS anchor
        _isAnchorSet = _arVps2Manager.TryTrackAnchor(
            anchorPayload: location.Payload,
            anchorOut: out _anchor);

        if (!_isAnchorSet)
        {
            Debug.Log("Failed to track anchor");
            return;
        }
        
        // Hide the sites list UI and show the localization status panel
        _sitesTargetListManager.transform.Find("ScrollList").gameObject.SetActive(false);
        _localizationStatusPanel.SetActive(true);

        // Instantiate a visual marker at the coarse tracking position
        if (_anchorMarkerPrefab != null)
        {
            _coarseMarker = Instantiate(_anchorMarkerPrefab, _anchor.transform, true);
            _coarseMarker.transform.localPosition = Vector3.zero;
            _coarseMarker.transform.localRotation = Quaternion.identity;
            _coarseMarker.transform.localScale = Vector3.one;
        }

        // Store the payload and begin asynchronous mesh download
        _anchorPayload = location.Payload;
        _ = InstantiateAnchorMeshAsync(siteName);
    }

    private async Task InstantiateAnchorMeshAsync(string siteName)
    {
        TextDebugger.Instance.UpdateDebugText2("Site name to instance: " + siteName);
        
        // Only attempt to download the mesh once per session
        if (_didDownloadMesh || !_downloadMeshToggle.isOn || !_isAnchorSet)
        {
            return;
        }

        if (string.IsNullOrEmpty(_anchorPayload))
        {
            Debug.LogError("Tried to download anchor mesh without a payload.");
            return;
        }
        
        // Show loading indicator while downloading
        _downloadLoadingIcon.enabled = true;
        
        // Download the mesh for the location (scanned 3D geometry)
        var mesh = await _meshManager.GetLocationMeshForPayloadAsync(_anchorPayload, 0, false, true);
        
        // Hide the loading indicator
        _downloadLoadingIcon.enabled = false;

        if (mesh == null)
        {
            _downloadMeshToggle.isOn = false;
            Debug.LogError("Mesh download failed");
            return;
        }

        // Assign the mesh and apply visual material
        _refinedMarker = mesh;
        _refinedMarker.transform.SetParent(_anchor.transform, false);
        AIManager.ShowInstructions();
        _refinedMarker.SetActive(true);
        
        // Apply grid material to all renderers in the mesh
        foreach (Renderer r in _refinedMarker.GetComponentsInChildren<Renderer>()) {
            r.material = gridMaterial;
        }
        
        // Register the mesh transform for spatial object instantiation
        AnchorRaycastManager.instance.SetInstancedRoomTransform(_refinedMarker.transform);
        InstanceAreaObjects(siteName);
        _didDownloadMesh = true;
    }

    /// <summary>
    /// Instantiates all area-specific spatial objects based on the selected site.
    /// Routes to the appropriate object array based on the site name.
    /// </summary>
    /// <param name="siteName">The name of the site to instantiate objects for</param>
    public void InstanceAreaObjects(string siteName)
    {
        TextDebugger.Instance.UpdateDebugText2("Site name to instance: " + siteName);
        
        // Select the appropriate area objects based on the site
        AreaObject[] areas = null;
        if (siteName == "FitnessLocation") areas = _officeObjects;       // Gym/Fitness area
        else if (siteName == "GameZone") areas = _gamesObjects;           // Games area
        else if (siteName == "CoffeeShop") areas = _coffeeObjects;        // Coffee/Cafe area
        
        // Instantiate each area object at its designated position and scale
        if (areas != null)
        {
            for (int i = 0; i < areas.Length; i++)
            {
                AreaObject areaObject = areas[i];
                GameObject obj = areaObject.gameObject;
                Vector3 pos = areaObject.position;
                float sca = areaObject.scale;
                InstanceAreaObject(obj, pos, sca);
            }
        }
    }

    /// <summary>
    /// Instantiates a single spatial object at the specified position and scale.
    /// Objects are parented to the refined mesh marker for proper spatial relationship.
    /// </summary>
    /// <param name="gameObject">The prefab to instantiate</param>
    /// <param name="position">The local position within the room</param>
    /// <param name="scale">The scale factor to apply</param>
    public void InstanceAreaObject(GameObject gameObject, Vector3 position, float scale)
    {
        if (gameObject == null) return;
        
        // Instantiate the object as a child of the refined mesh marker
        GameObject spatialObjectInstance = Instantiate(gameObject, _refinedMarker.transform);
        spatialObjectInstance.transform.localScale = Vector3.one * scale;
        spatialObjectInstance.transform.localPosition = position;
    }

    /// <summary>
    /// Controls visibility of anchor visual markers based on VPS2 tracking state.
    /// Shows refined mesh only during precise tracking, coarse marker during coarse tracking.
    /// </summary>
    /// <param name="trackingState">The current VPS2 tracking state</param>
    private void ToggleAnchorMarker(Vps2TrackingState trackingState)
    {
        // The refined mesh (downloaded geometry) should only appear when we have precise tracking
        // Otherwise, display the default coarse anchor marker for visibility
        if (_refinedMarker != null)
            _refinedMarker.gameObject.SetActive(trackingState == Vps2TrackingState.Precise);
        if (_coarseMarker != null)
            _coarseMarker.gameObject.SetActive(trackingState == Vps2TrackingState.Coarse ||
                                               (trackingState == Vps2TrackingState.Precise && _refinedMarker == null));
    }

    /// <summary>
    /// Handles mesh download toggle changes.
    /// </summary>
    /// <param name="isEnabled">Whether mesh download is enabled</param>
    private void DownloadMesh_OnToggleValueChanged(bool isEnabled)
    {
        if (isEnabled && _refinedMarker == null)
        {
            // Try to download the mesh again
            // _ = InstantiateAnchorMeshAsync();
        }
    }
}

[Serializable]
public struct AreaObject
{
    public GameObject gameObject;
    public Vector3 position;
    public float scale;
}