from ultralytics import YOLO
import torch

def train_model():
    # Use GPU if available, otherwise fallback to CPU
    device = '0' if torch.cuda.is_available() else 'cpu'
    
    # Load the YOLOv8 medium model pre-trained weights
    model = YOLO('yolov8m.pt')

    # Train the model on the synthetic dataset
    model.train(
        data=r'<PATH_TO_YOUR_DATA_YAML>', # Path to the YAML file describing the dataset classes
        epochs=50,
        patience=20,
        imgsz=1024,
        batch=16,
        device=device,
        workers=4,
        project='Experimento_1_1',
        name='v8m_synthetic',
        save=True,
        exist_ok=True,
        pretrained=True,
        optimizer='auto',
        verbose=True
    )

    return True

if __name__ == '__main__':
    train_model()