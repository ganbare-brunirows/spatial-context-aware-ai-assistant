import os
import shutil
import subprocess
import json
import time

# Import custom pipeline modules
from traductor_maestro import process_and_split_dataset
from train import train_model
from organizer import organize_and_export
from GeminiAnalyzer import gemini_cli_audition

import sys
print(f"DEBUG: I am running from: {sys.executable}")

# Define master directories for the pipeline
BASE_DIR = r"<YOUR_DATA_DIRECTORY>" 
DATASET_RAW = os.path.join(BASE_DIR, "dataset_raw")
YOLO_DATASET = os.path.join(BASE_DIR, "yolo_dataset")
OUTPUTS = os.path.join(BASE_DIR, "outputs")
SCRIPTS = os.path.join(BASE_DIR, "scripts")

def clean_workspace():
    """
    Cleans up old datasets to prevent data contamination between runs.
    """
    print("[1/N] Cleaning data from workspace...")
    target_dirs = [
        DATASET_RAW,
        os.path.join(YOLO_DATASET, "images", "train"),
        os.path.join(YOLO_DATASET, "labels", "train"),
        os.path.join(YOLO_DATASET, "images", "val"),
        os.path.join(YOLO_DATASET, "labels", "val"),
    ]

    for directory in target_dirs:
        if os.path.exists(directory):
            for filename in os.listdir(directory):
                file_path = os.path.join(directory, filename)
                try:
                    if os.path.isfile(file_path) or os.path.islink(file_path):
                        os.unlink(file_path)
                    elif os.path.isdir(file_path):
                        shutil.rmtree(file_path)
                except Exception as e:
                    print(f"Error deleting {file_path}: {e}")
    print("Space Cleaned")

def execute_replicator():
    """
    Triggers NVIDIA Isaac Sim in headless mode to generate synthetic data.
    """
    print("[2/N] Executing Omniverse Replicator...")
    omni_exe = r"<YOUR_ISAAC_SIM_PYTHON_PATH>"  
    script_replicator = os.path.join(SCRIPTS, "UnifiedReplicator.py")
    usd_path = os.path.join(BASE_DIR, "FirstExperiment.usd") 
    max_execs = 500

    # Command to run Isaac Sim with the Replicator script
    command = [
        omni_exe,
        script_replicator,
        "--no-window",
        "--usd_path", usd_path,
        "--execs", str(max_execs)
    ]

    try:
        process = subprocess.run(command, check=True, text=True)
        print("Omniverse finished data generation")

    except subprocess.CalledProcessError as e:
        print(f"Error in execution of replicator: {e.returncode}")
        return False
    return True

def main():
    """
    Master orchestrator: Cleans workspace, generates data, formats it, 
    trains the model, organizes the output, and audits the results.
    """
    clean_workspace()
    
    success = execute_replicator()
    if success:
        # Convert Isaac Sim labels to YOLO format
        classes = process_and_split_dataset(DATASET_RAW, YOLO_DATASET)
        if classes:
            # Trigger YOLO training
            training_success = train_model()
            if training_success:
                print("Training Completed")
                
                # Export weights to ONNX
                organizer_success = organize_and_export()
                if organizer_success:
                    # Run an automated audit on the training results using the Gemini CLI
                    gemini_cli_audition(os.path.join(SCRIPTS, "runs", "detect", "Experimento_1_1", "v8m_synthetic"))
            else:
                print("Error: Training failed")
        else:
            print("Error: No classes were detected in the dataset.")
    else:
        print("Error: Isaac Sim generation failed.")

if __name__ == "__main__":
    main()
