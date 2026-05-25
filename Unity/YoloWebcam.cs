using UnityEngine;
using UnityEngine.UI;
using Unity.InferenceEngine;
using System.Collections;
using UnityEngine.Networking;
using TMPro;
using System.Collections.Generic;
using System;
using NianticSpatial.NSDK.AR.Sites;

/// <summary>
/// Handles YOLO-based object detection via webcam and integrates with N8N workflow automation.
/// Detects objects in real-time using the Sentis inference engine and sends results to a webhook.
/// </summary>
public class YoloWebcam : MonoBehaviour
{
    // Class names for YOLO model predictions
    string[] modelNames = new string[] { "box", "cylinder", "pig", "sphere", "torus" };
    
    [Header("AI Configuration")]
    public ModelAsset yoloModelAsset;
    public RawImage webcamScreen;
    public RectTransform uiBox;
    [SerializeField]
    private TextMeshProUGUI textBox, buttonText;
    [SerializeField]
    private Button photoButton;

    // Webcam and rendering components
    private WebCamTexture webcamTexture;
    private RenderTexture squareTexture;
    private Worker worker;
    private Tensor<float> inputTensor;

    // YOLO model configuration
    private const int imageSize = 1024;
    private string detectedClass = "";
    private bool isAIBusy = false;
    private N8NResponseData n8nResponseData;

    // Scene integration references
    [SerializeField]
    private VPS2LocalizeDemo vpsLocalizer;
    [SerializeField]
    private SitesTargetListManager sitesManager;
    [SerializeField]
    private GameObject instructionsObject;
    
    // Location sprites for UI display
    [SerializeField]
    private Sprite _fitnessLocationSprite, _gameZoneSprite, _coffeeShopSprite;
    private Dictionary<string, Sprite> _locationSprites = new Dictionary<string, Sprite>();
    [SerializeField]
    private Image _placeImage;

    private void Start()
    {
        // Map location names to their corresponding UI sprites
        _locationSprites.Add("FitnessLocation", _fitnessLocationSprite);
        _locationSprites.Add("CoffeeShop", _coffeeShopSprite);
        _locationSprites.Add("GameZone", _gameZoneSprite);
        
        // Find the back-facing camera device (not front-facing)
        WebCamDevice[] devices = WebCamTexture.devices;
        string backCamName = "";
        foreach (var cam in devices)
        {
            if (!cam.isFrontFacing)
            {
                backCamName = cam.name;
                break;
            }
        }

        // Initialize webcam texture and render target
        webcamTexture = new WebCamTexture(backCamName, 1280, 720);
        squareTexture = new RenderTexture(imageSize, imageSize, 0, RenderTextureFormat.ARGB32);

        webcamScreen.texture = squareTexture;
        webcamTexture.Play();

        // Initialize the YOLO model and inference engine
        Model model = ModelLoader.Load(yoloModelAsset);
        worker = new Worker(model, BackendType.GPUCompute);
        inputTensor = new Tensor<float>(new TensorShape(1, 3, imageSize, imageSize));

        Debug.Log("Camera and Sentis Engine Ready");
    }

    /// <summary>
    /// Processes each frame from the webcam and renders it to the square texture.
    /// Handles aspect ratio conversion and rotation transformations.
    /// </summary>
    private void Update()
    {
        if (!webcamTexture.didUpdateThisFrame) return;

        // Account for device rotation
        int angle = webcamTexture.videoRotationAngle;
        bool isPortrait = angle == 90 || angle == 270;
        
        // Calculate visual dimensions based on device orientation
        float visualWidth = isPortrait ? webcamTexture.height : webcamTexture.width;
        float visualHeight = isPortrait ? webcamTexture.width : webcamTexture.height;
        float ratioVisual = visualWidth / visualHeight;

        // Calculate scaling factors to maintain aspect ratio in square texture
        float scaleX = 1f;
        float scaleY = 1f;

        if (ratioVisual > 1f) scaleY = 1f / ratioVisual;
        else scaleX = ratioVisual / 1f;

        float drawW = isPortrait ? scaleY : scaleX;
        float drawH = isPortrait ? scaleX : scaleY;
        float drawX = (1f - drawW) / 2f;
        float drawY = (1f - drawH) / 2f;

        // Render the webcam texture to the square render texture with transformations
        RenderTexture temp = RenderTexture.active;
        RenderTexture.active = squareTexture;
        GL.Clear(false, true, Color.black);

        GL.PushMatrix();
        GL.LoadOrtho();

        // Apply transformation matrices for rotation and mirroring
        Matrix4x4 toCenter = Matrix4x4.Translate(new Vector3(-0.5f, -0.5f, 0));
        Matrix4x4 rotation = Matrix4x4.Rotate(Quaternion.Euler(0, 0, -angle));
        float mirrorX = 1f;
        Matrix4x4 mirrorMat = Matrix4x4.Scale(new Vector3(mirrorX, 1f, 1f));
        Matrix4x4 fromCenter = Matrix4x4.Translate(new Vector3(0.5f, 0.5f, 0));
        Matrix4x4 matrix = fromCenter * mirrorMat * rotation * toCenter;
        
        GL.MultMatrix(matrix);
        Graphics.DrawTexture(new Rect(drawX, drawY, drawW, drawH), webcamTexture);
        GL.PopMatrix();

        RenderTexture.active = temp;
    }

    /// <summary>
    /// Captures the current frame and processes it through the YOLO detector.
    /// </summary>
    public void CapturePhoto()
    {
        if (isAIBusy)
        {
            Debug.Log("AI is currently busy processing a previous photo.");
            return;
        }

        uiBox.gameObject.SetActive(false);
        if (buttonText != null)
        {
            buttonText.text = "Analyzing Photo...";
            photoButton.interactable = false;
        }

        StartCoroutine(ProcessAI());
    }

    /// <summary>
    /// Runs YOLO inference on the captured image and detects objects.
    /// Parses the model output to find the highest confidence detection.
    /// </summary>
    private IEnumerator ProcessAI()
    {
        isAIBusy = true;
        
        // Convert the render texture to a tensor for model input
        var t = new TextureTransform().SetTensorLayout(TensorLayout.NCHW);
        TextureConverter.ToTensor(squareTexture, inputTensor, t);

        // Schedule the inference on the GPU
        IEnumerator enumerator = worker.ScheduleIterable(inputTensor);
        while (enumerator.MoveNext())
        {
            yield return null;
        }

        // Retrieve and process the model output
        Tensor<float> outputTensor = worker.PeekOutput() as Tensor<float>;
        outputTensor.CompleteAllPendingOperations();
        float[] downloadedData = outputTensor.DownloadToArray();


        // Parse YOLO output: [batch, classes+4, predictions]
        int numClasses = 5;
        int numPredictions = outputTensor.shape[2];
        float bestGlobalConfidence = 0f;
        int bestDetectedClass = -1;
        int winningBoxIndex = -1;

        // Find the prediction with highest confidence
        for (int i = 0; i < numPredictions; ++i)
        {
            float bestLocalConfidence = 0f;
            int localClass = 1;

            // Find the class with highest confidence for this prediction
            for (int c = 0; c < numClasses; ++c)
            {
                int flattenedIndex = ((c + 4) * numPredictions) + i;
                float confidence = downloadedData[flattenedIndex];
                if (confidence > bestLocalConfidence)
                {
                    bestLocalConfidence = confidence;
                    localClass = c;
                }
            }
            
            // Track the globally best prediction
            if (bestLocalConfidence > bestGlobalConfidence)
            {
                bestGlobalConfidence = bestLocalConfidence;
                bestDetectedClass = localClass;
                winningBoxIndex = i;
            }
        }
        
        // If a confident detection was found, display and process it
        if (bestGlobalConfidence > 0.6f && winningBoxIndex != -1)
        {
            // Extract bounding box coordinates from the model output
            float centerX = downloadedData[(0 * numPredictions) + winningBoxIndex];
            float centerY = downloadedData[(1 * numPredictions) + winningBoxIndex];
            float width = downloadedData[(2 * numPredictions) + winningBoxIndex];
            float height = downloadedData[(3 * numPredictions) + winningBoxIndex];

            // Convert to Unity screen coordinates
            float unityX = centerX - (imageSize / 2f);
            float unityY = (imageSize / 2f) - centerY;

            // Display the detection box on screen
            uiBox.gameObject.SetActive(true);
            uiBox.anchoredPosition = new Vector2(unityX, unityY);
            uiBox.sizeDelta = new Vector2(width, height);

            // Send the detected class to the N8N workflow
            detectedClass = modelNames[bestDetectedClass];
            SendToN8N();
            if (buttonText != null) buttonText.text = $"Waiting instructions for {detectedClass}";
            textBox.text = "Waiting...";
        } 
        else
        {
            // No confident detection found
            uiBox.gameObject.SetActive(false);
            if (buttonText != null)
            {
                buttonText.text = "Nothing found. Try again!";
                photoButton.interactable = true;
            }
            detectedClass = "";
        }
        isAIBusy = false;
    }

    /// <summary>
    /// Cleans up webcam and inference engine resources when the script is disabled.
    /// </summary>
    private void OnDisable()
    {
        if (squareTexture != null) squareTexture.Release();
        if (webcamTexture != null) webcamTexture.Stop();
        worker?.Dispose();
        inputTensor?.Dispose();
    }

    /// <summary>
    /// Sends the detected object class to the N8N automation workflow via webhook.
    /// </summary>
    public void SendToN8N()
    {
        if (string.IsNullOrEmpty(detectedClass))
        {
            Debug.LogWarning("No object detected to send.");
            return;
        }
        Debug.Log($"Class send to n8n is {detectedClass}");
        // PLACEHOLDER_WEBHOOK_URL: Replace with your actual N8N webhook endpoint
        StartCoroutine(PostWebhook("https://n8n.PLACEHOLDER_DOMAIN/webhook/PLACEHOLDER_WEBHOOK_ID", detectedClass));
    }

    /// <summary>
    /// Posts detection data to the N8N webhook endpoint.
    /// </summary>
    /// <param name="url">The N8N webhook URL</param>
    /// <param name="data">The detected class data to send</param>
    IEnumerator PostWebhook(string url, string data)
    {
        // Format the data as JSON with timestamp
        string json = "{\"tagID\":\"" + data + "\", \"timestamp\":\"" + System.DateTime.Now.ToString("o") + "\"}";
        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            // Prepare the request body
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(json);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                Debug.Log("Successfully sent to n8n");
                string responseText = request.downloadHandler.text;
                HandleServerResponse(responseText);
            }
            else
            {
                Debug.LogError("Error sending to n8n: " + request.error);
            }
        }
    }

    /// <summary>
    /// Processes the JSON response from the N8N workflow.
    /// Extracts location and instruction data for display.
    /// </summary>
    /// <param name="response">The JSON response from the webhook</param>
    private void HandleServerResponse(string response)
    {
        Debug.Log("Raw Response from n8n: " + response);
        
        // Clean up markdown code blocks if present
        string cleanJson = response.Replace("```json", "").Replace("```", "").Trim();
        try
        {
            // Parse the JSON response into the data model
            N8NResponseData parsedData = JsonUtility.FromJson<N8NResponseData>(cleanJson);
            if (parsedData != null)
            {
                Debug.Log($"Location: {parsedData.place}");
                Debug.Log($"Instructions: {parsedData.instructions}");
                n8nResponseData = parsedData;
                if (textBox != null)
                {
                    photoButton.interactable = true;
                    ShowPlace();
                }
                StartCoroutine(LocalizeToSiteFromInstructions());
            }
            else
            {
                Debug.LogError("Failed to parse JSON into N8NResponseData.");
                if (textBox != null) textBox.text = cleanJson;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError("Json parsing error: " + e.Message);
            if (textBox != null) textBox.text = cleanJson;
        }
    }

    /// <summary>
    /// Displays the instructions object with the appropriate location sprite.
    /// </summary>
    public void ShowInstructionsObject()
    {
        instructionsObject.SetActive(true);
        _placeImage.enabled = true;
        Sprite sp = _locationSprites[n8nResponseData.place];
        _placeImage.sprite = sp;
    }

    /// <summary>
    /// Localizes to the appropriate site based on the N8N workflow instructions.
    /// Triggers VPS localization to the detected location.
    /// </summary>
    private IEnumerator LocalizeToSiteFromInstructions()
    {
        TextDebugger.Instance.UpdateDebugText($"N8N Response: {n8nResponseData.place}");
        yield return new WaitForSeconds(1.0f);
        sitesManager.PrintSites(n8nResponseData.place);
        Tuple<SiteInfo, AssetInfo> siteTuple = sitesManager.GetSiteTuple(n8nResponseData.place);
        SiteInfo siteInfo = siteTuple.Item1;
        TextDebugger.Instance.UpdateDebugText($"Site Info: {siteInfo.Id}");
        yield return new WaitForSeconds(1.0f);
        SitesTargetListManager.AnchorSelectedArgs args = sitesManager.LocalizeToSiteSentis(siteInfo);
        TextDebugger.Instance.UpdateDebugText($"Args Name: {args.Name}");
        yield return new WaitForSeconds(1.0f);
        vpsLocalizer.SitesTargetListManager_OnLocationSelected(args, siteTuple.Item1.Name);
        TextDebugger.Instance.UpdateDebugText("On Location Selected");
    }

    /// <summary>
    /// Displays the detected location and instructs user to navigate to it.
    /// </summary>
    public void ShowPlace()
    {
        ShowInstructionsObject();
        textBox.text = $"To interact with the {detectedClass}, please go to {n8nResponseData.place} and scan the place.";

    }

    /// <summary>
    /// Displays the AI-generated instructions for interacting with the detected object.
    /// </summary>
    public void ShowInstructions()
    {
        _placeImage.enabled = false;
        textBox.text = $"Instructions for {detectedClass}:\n\n{n8nResponseData.instructions}";
    }
}

/// <summary>
/// Data model for deserializing the N8N webhook response.
/// Contains location information and usage instructions.
/// </summary>
[System.Serializable]
public class N8NResponseData
{
    public string place;            // Location identifier
    public string instructions;     // User-facing instructions
}
        WebCamDevice[] devices = WebCamTexture.devices;
        string backCamName = "";
        foreach (var cam in devices)
        {
            if (!cam.isFrontFacing)
            {
                backCamName = cam.name;
                break;
            }
        }

        webcamTexture = new WebCamTexture(backCamName, 1280, 720);
        squareTexture = new RenderTexture(imageSize, imageSize, 0, RenderTextureFormat.ARGB32);

        webcamScreen.texture = squareTexture;
        webcamTexture.Play();

        Model model = ModelLoader.Load(yoloModelAsset);
        worker = new Worker(model, BackendType.GPUCompute);
        inputTensor = new Tensor<float>(new TensorShape(1, 3, imageSize, imageSize));

        Debug.Log("Camera and Sentis Engine Ready");
    }

    private void Update()
    {
        if (!webcamTexture.didUpdateThisFrame) return;

        int angle = webcamTexture.videoRotationAngle;
        bool isPortrait = angle == 90 || angle == 270;
        
        float visualWidth = isPortrait ? webcamTexture.height : webcamTexture.width;
        float visualHeight = isPortrait ? webcamTexture.width : webcamTexture.height;
        float ratiovisual = visualWidth / visualHeight;

        float scaleX = 1f;
        float scaleY = 1f;

        if (ratiovisual > 1f) scaleY = 1f / ratiovisual;
        else scaleX = ratiovisual / 1f;

        float drawW = isPortrait ? scaleY : scaleX;
        float drawH = isPortrait ? scaleX : scaleY;
        float drawX = (1f - drawW) / 2f;
        float drawY = (1f - drawH) / 2f;

        RenderTexture temp = RenderTexture.active;
        RenderTexture.active = squareTexture;
        GL.Clear(false, true, Color.black);

        GL.PushMatrix();
        GL.LoadOrtho();

        Matrix4x4 toCenter = Matrix4x4.Translate(new Vector3(-0.5f, -0.5f, 0));
        Matrix4x4 rotation = Matrix4x4.Rotate(Quaternion.Euler(0, 0, -angle));
        float mirrorX = 1f;
        Matrix4x4 mirrorMat = Matrix4x4.Scale(new Vector3(mirrorX, 1f, 1f));
        Matrix4x4 fromCenter = Matrix4x4.Translate(new Vector3(0.5f, 0.5f, 0));
        Matrix4x4 matrix = fromCenter * mirrorMat * rotation * toCenter;
        
        GL.MultMatrix(matrix);
        Graphics.DrawTexture(new Rect(drawX, drawY, drawW, drawH), webcamTexture);
        GL.PopMatrix();

        RenderTexture.active = temp;
    }

    public void CapturePhoto()
    {
        if (isAIBusy)
        {
            Debug.Log("AI is currently busy processing a previous photo.");
            return;
        }

        uiBox.gameObject.SetActive(false);
        if (buttonText != null)
        {
            buttonText.text = "Analyzing Photo...";
            photoButton.interactable = false;
        }

        StartCoroutine(ProcessAI());
    }

    private IEnumerator ProcessAI()
    {
        isAIBusy = true;
        var t = new TextureTransform().SetTensorLayout(TensorLayout.NCHW);
        TextureConverter.ToTensor(squareTexture, inputTensor, t);

        IEnumerator enumerator = worker.ScheduleIterable(inputTensor);
        while (enumerator.MoveNext())
        {
            yield return null;
        }

        Tensor<float> outputTensor = worker.PeekOutput() as Tensor<float>;
        outputTensor.CompleteAllPendingOperations();
        float[] downloadedData = outputTensor.DownloadToArray();


        int numClasses = 5;
        int numPredictions = outputTensor.shape[2];
        float bestGlobalConfidence = 0f;
        int bestDetecetedClass = -1;
        int winningBoxIndex = -1;

        for (int i = 0; i < numPredictions; ++i)
        {
            float bestLocalConfidence = 0f;
            int localClass = 1;

            for (int c = 0; c < numClasses; ++c)
            {
                int flattenedIndex = ((c + 4) * numPredictions) + i;
                float confidence = downloadedData[flattenedIndex];
                if (confidence > bestLocalConfidence)
                {
                    bestLocalConfidence = confidence;
                    localClass = c;
                }
            }
            if (bestLocalConfidence > bestGlobalConfidence)
            {
                bestGlobalConfidence = bestLocalConfidence;
                bestDetecetedClass = localClass;
                winningBoxIndex = i;
            }
        }
        if (bestGlobalConfidence > 0.6f && winningBoxIndex != -1)
        {
            float centerX = downloadedData[(0 * numPredictions) + winningBoxIndex];
            float centerY = downloadedData[(1 * numPredictions) + winningBoxIndex];
            float width = downloadedData[(2 * numPredictions) + winningBoxIndex];
            float height = downloadedData[(3 * numPredictions) + winningBoxIndex];

            float unityX = centerX - (imageSize / 2f);
            float unityY = (imageSize / 2f) - centerY;

            uiBox.gameObject.SetActive(true);
            uiBox.anchoredPosition = new Vector2(unityX, unityY);
            uiBox.sizeDelta = new Vector2(width, height);

            detectedClass = modelNames[bestDetecetedClass];
            SentToN8N();
            if (buttonText != null) buttonText.text = $"Waiting instructions for {detectedClass}";
            textBox.text = "Waiting...";
        } else
        {
            uiBox.gameObject.SetActive(false);
            if (buttonText != null)
            {
                buttonText.text = "Nothing found. Try again!";
                photoButton.interactable = true;
            }
            detectedClass = "";
        }
        isAIBusy = false;
    }

    private void OnDisable()
    {
        if (squareTexture != null) squareTexture.Release();
        if (webcamTexture != null) webcamTexture.Stop();
        worker?.Dispose();
        inputTensor?.Dispose();
    }

    public void SentToN8N()
    {
        if (string.IsNullOrEmpty(detectedClass))
        {
            Debug.LogWarning("No object detected to send.");
            return;
        }
        Debug.Log($"Class send to n8n is {detectedClass}");
        // PLACEHOLDER_WEBHOOK_URL: Replace with your actual N8N webhook endpoint
        StartCoroutine(PostWebhook("https://n8n.PLACEHOLDER_DOMAIN/webhook/PLACEHOLDER_WEBHOOK_ID", detectedClass));
    }

    IEnumerator PostWebhook(string url, string data)
    {
        string json = "{\"tagID\":\"" + data + "\", \"timestamp\":\"" + System.DateTime.Now.ToString("o") + "\"}";
        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(json);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                Debug.Log("Succesfully sent to n8n");
                string responseText = request.downloadHandler.text;
                HandleServerResponse(responseText);
            }
            else
            {
                Debug.LogError("Error sebnding to n8n: " + request.error);
            }
        }
    }

    private void HandleServerResponse(string response)
    {
        Debug.Log("Raw Response from n8n: " + response);
        string cleanJson = response.Replace("```json", "").Replace("```", "").Trim();
        try
        {
            N8NResponseData parsedData = JsonUtility.FromJson<N8NResponseData>(cleanJson);
            if (parsedData != null)
            {
                Debug.Log($"Lugar: {parsedData.place}");
                Debug.Log($"Instructions:  {parsedData.instructions}");
                n8nResponseData = parsedData;
                if (textBox != null)
                {
                    photoButton.interactable = true;
                    ShowPlace();
                }
                StartCoroutine(LocalizesSiteFromInstructions());
            }
            else
            {
                Debug.LogError("Failed to plarse JSON into N8nResponseData.");
                if (textBox != null) textBox.text = cleanJson;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError("Json parsing error: " + e.Message);
            if (textBox != null) textBox.text = cleanJson;
        }
    }

    public void ShowInstructionsObject()
    {
        instructionsObject.SetActive(true);
        _placeImage.enabled = true;
        Sprite sp = _locationSprites[n8nResponseData.place];
        _placeImage.sprite = sp;
    }

    /// <summary>
    /// Localizes to the appropriate site based on the N8N workflow instructions.
    /// Triggers VPS localization to the detected location.
    /// </summary>
    private IEnumerator LocalizeToSiteFromInstructions()
    {
        TextDebugger.Instance.UpdateDebugText($"N8N Response: {n8nResponseData.place}");
        yield return new WaitForSeconds(1.0f);
        sitesManager.PrintSites(n8nResponseData.place);
        Tuple<SiteInfo, AssetInfo> siteTuple = sitesManager.GetSiteTuple(n8nResponseData.place);
        SiteInfo siteInfo = siteTuple.Item1;
        TextDebugger.Instance.UpdateDebugText($"Site Info: {siteInfo.Id}");
        yield return new WaitForSeconds(1.0f);
        SitesTargetListManager.AnchorSelectedArgs args = sitesManager.LocalizeToSiteSentis(siteInfo);
        TextDebugger.Instance.UpdateDebugText($"Args Name: {args.Name}");
        yield return new WaitForSeconds(1.0f);
        vpsLocalizer.SitesTargetListManager_OnLocationSelected(args, siteTuple.Item1.Name);
        TextDebugger.Instance.UpdateDebugText("On Location Selected");
    }

    public void ShowPlace()
    {
        ShowInstructionsObject();
        textBox.text = $"To interact with the {detectedClass}, please go to {n8nResponseData.place} and scan the place.";

    }

    public void ShowInstructions()
    {
        _placeImage.enabled = false;
        textBox.text = $"Instructions for {detectedClass}:\n\n{n8nResponseData.instructions}";
    }
}

[System.Serializable]
public class N8NResponseData
{
    public string place;
    public string instructions;
}