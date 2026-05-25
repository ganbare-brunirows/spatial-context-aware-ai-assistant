using UnityEngine;

/// <summary>
/// Makes this game object continuously face the camera while maintaining horizontal plane orientation.
/// Useful for UI elements or objects that should always be readable from the user's viewpoint.
/// </summary>
public class LookAtCamera : MonoBehaviour
{
    // Reference to the main camera's transform
    private Transform _mainCameraTransform;
    
    void Start()
    {
        // Find the AnchorRaycastManager and get its camera transform
        AnchorRaycastManager arm = GameObject.FindAnyObjectByType<AnchorRaycastManager>();
        if (arm != null)
        {
            _mainCameraTransform = arm.gameObject.transform;
        } 
        else
        {
            TextDebugger.Instance.UpdateDebugText("No main camera found in the scene!");
        }
    }

    /// <summary>
    /// Called after all Update functions in LateUpdate.
    /// Rotates this object to face the camera while keeping it level on the XZ plane.
    /// </summary>
    void LateUpdate()
    {
        if (_mainCameraTransform == null) return;
        
        // Calculate direction vector from this object to the camera
        Vector3 directionToCamera = _mainCameraTransform.position - transform.position;
        
        // Zero out the Y component to keep the object level (no vertical rotation)
        directionToCamera.y = 0.0f;
        
        // Only rotate if there is a valid direction
        if (directionToCamera != Vector3.zero)
        {
            Quaternion targetRotation = Quaternion.LookRotation(directionToCamera);
            transform.rotation = targetRotation;
        }
    }
}
