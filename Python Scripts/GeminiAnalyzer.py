import subprocess
import os

def gemini_cli_audition(csv_path):
    """
    Uses the Antigravity (Gemini) CLI to automatically analyze 
    the YOLO training metrics and recommend hyperparameter adjustments.
    """
    if not os.path.exists(csv_path):
        return
        
    with open(csv_path, 'r') as f:
        csv_data = f.read()

    # Create the prompt for the AI agent
    message = (
        "Technically analyze these YOLOv8 training results. "
        "Tell me if I should adjust the Learning Rate or patience based on this data: "
        f"\n\n{csv_data}"
    )

    try:
        # Trigger the CLI externally to process the request
        result = subprocess.run(
            ['gemini', 'ask'],
            input = message,
            text = True,
            capture_output=True,
            encoding='utf-8' 
        )
        print("\n--- RESPONSE FROM YOUR GEMINI AGENT ---")
        print(result.stdout)
    except Exception as e:
        print(f"Connecting with CLI Error: {e}")