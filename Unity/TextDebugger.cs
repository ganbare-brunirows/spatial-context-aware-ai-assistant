using UnityEngine;
using TMPro;

/// <summary>
/// Singleton utility for displaying debug information to the UI.
/// Provides two separate text display areas for different categories of debug messages.
/// </summary>
public class TextDebugger : MonoBehaviour
{
    // Singleton instance for global access
    public static TextDebugger Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
    }

    // Primary and secondary debug text UI elements
    [SerializeField]
    private TextMeshProUGUI debugTextPrimary;
    
    [SerializeField]
    private TextMeshProUGUI debugTextSecondary;

    /// <summary>
    /// Updates the primary debug text display.
    /// </summary>
    /// <param name="text">The text to display</param>
    public void UpdateDebugText(string text)
    {
        debugTextPrimary.text = text;
    }

    /// <summary>
    /// Updates the secondary debug text display.
    /// Useful for showing multiple pieces of information simultaneously.
    /// </summary>
    /// <param name="text">The text to display</param>
    public void UpdateDebugText2(string text)
    {
        debugTextSecondary.text = text;
    }
}
