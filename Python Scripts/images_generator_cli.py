import yaml
import subprocess
import os
import time

def generate_images_from_yaml():
    # Define placeholder paths for YAML and output directory
    yaml_path = r"<PATH_TO_YOUR_DATA_YAML>"
    output_dir = r"<OUTPUT_IMAGES_DIR>"
    
    os.makedirs(output_dir, exist_ok=True)

    # Read the YAML file to extract the training classes
    try:
        with open(yaml_path, 'r', encoding='utf-8') as file:
            data = yaml.safe_load(file)
            classes = data.get('names', [])
    except Exception as e:
        print(f"Error reading Yaml file: {e}")
        return
    
    print(f"Classes found: {classes}")
    
    if isinstance(classes, dict):
        class_names = list(classes.values())
    else:
        class_names = classes

    # For each class, use the Antigravity CLI (Gemini) to generate UI framing images
    for name in class_names:
        print(f"\nGenerating image for class: '{name}'...")
        prompt = f"Generate an image that functions as a frame for a user interface. I want the frame to be based on '{name}'. The background of the image must be black to use a 'multiply' blending mode."       
        
        # Construct the CLI command to trigger image generation
        cli_command = f'gemini "{prompt}"'
        print(f"Exact command that python will execute: {cli_command}")
        try:
            result = subprocess.run(
                cli_command,
                text=True,
                capture_output=True,
                shell=True
            )
            print(f"Return Code (0 is success, otherwise error): {result.returncode}")
            print(f"--- STDOUT (Standard Output) ---\n{result.stdout}")
            print(f"--- STDERR (Error Output) ---\n{result.stderr}") 
            
            # Pause to avoid rate limits
            time.sleep(5)
        except Exception as e:
            print(f"Error executing CLI for '{name}': {e}")

if __name__ == "__main__":
    generate_images_from_yaml()