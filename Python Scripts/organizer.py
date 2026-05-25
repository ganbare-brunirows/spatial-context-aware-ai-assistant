import os
import shutil
from ultralytics import YOLO

def organize_and_export():
    # Define placeholder for the project's base directory
    base_path = r"<YOUR_PROJECT_DATA_DIR>"
    
    # Locate the best weights generated from the YOLO training run
    run_weights = os.path.join(base_path, "scripts", "runs", "detect", "Experimento_1_1", "v8m_synthetic", "weights", "best.pt")
    output_dir = os.path.join(base_path, "outputs")
    os.makedirs(output_dir, exist_ok=True)
    
    dest_pt = os.path.join(output_dir, "best.pt")

    if os.path.exists(run_weights):
        # Copy the best weights to the final output directory
        shutil.copy(run_weights, dest_pt)
        print(f"Model .pt moved to: {dest_pt}")

        # Export the PyTorch model to ONNX format for broader compatibility (e.g., Unity, Barracuda)
        model = YOLO(dest_pt)
        model.export(format="onnx", imgsz=1024, dynamic=True, simplify=True)
        print(f"ONNX Model generated at: {output_dir}")
        return True
    else:
        print(f"Error: The best.pt file was not found in the runs directory")
        return False

if __name__ == "__main__":
    organize_and_export()