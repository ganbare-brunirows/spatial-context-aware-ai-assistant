using NianticSpatial.NSDK.AR.Loader;
using UnityEngine;
using UnityEngine.InputSystem.Editor;

/// <summary>
/// Manages anchor raycasting and spatial object instantiation within a room coordinate system.
/// This class handles the creation of 3D objects positioned relative to a scanned room/space.
/// </summary>
public class AnchorRaycastManager : MonoBehaviour
{
    // Singleton instance for global access
    static public AnchorRaycastManager instance { get; private set; }
    
    // Prefab for the spatial object to be instantiated in the room
    [SerializeField] private GameObject _spatialObjectPrefab;
    
    private void Awake()
    {
        instance = this;
    }

    // Transform reference to the instantiated room for local coordinate conversion
    private Transform instancedRoomTransform;
    
    /// <summary>
    /// Instantiates a spatial object at the current phone position relative to the detected room.
    /// Converts world coordinates to room-local coordinates for proper placement.
    /// </summary>
    public void InstanceCube() {
        if (instancedRoomTransform == null)
        {
            TextDebugger.Instance.UpdateDebugText("There is no room");
            return;
        }
        
        // Get the current phone/camera world position
        Vector3 phoneWorldPosition = transform.position;
        
        // Convert world position to local coordinates within the room space
        Vector3 localPositionInRoom = instancedRoomTransform.InverseTransformPoint(phoneWorldPosition);
        TextDebugger.Instance.UpdateDebugText($"Local Position: {localPositionInRoom}");
        
        // Instantiate the spatial object within the room transform
        GameObject spatialObjectInstance = Instantiate(_spatialObjectPrefab, instancedRoomTransform);
        
        // Set the scale and position relative to the room
        spatialObjectInstance.transform.localScale = Vector3.one * 0.15f;
        spatialObjectInstance.transform.localPosition = localPositionInRoom;
    }

    /// <summary>
    /// Sets the transform reference for the instantiated room/space.
    /// This is used as the parent coordinate system for spatial objects.
    /// </summary>
    /// <param name="t">The transform representing the room's coordinate system</param>
    public void SetInstancedRoomTransform(Transform t)
    {
        instancedRoomTransform = t;
    }
}
