from ultralytics import YOLO

print("Loading the Artificial Intelligence...")

model = YOLO(r'<YOUR_MODEL_PATH>\best.pt') 

results = model.predict(source="0", show=True, conf=0.85)