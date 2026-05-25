import os
import argparse

# 1. Capture arguments before booting the application
parser = argparse.ArgumentParser()
parser.add_argument("--usd_path", help="Path to the USD stage")
parser.add_argument("--execs", type=int, default=100, help="Number of times the replicator will run")
args, unknown = parser.parse_known_args()

# 2. Start SimulationApp - This must happen before importing omni.replicator or omni.usd
from omni.isaac.kit import SimulationApp
app_config = {"headless": True}
simulation_app = SimulationApp(app_config)

# 3. Global imports (Now that the engine is running, these are safe to import)
import omni.usd
import omni.replicator.core as rep
from pxr import Usd
import omni.kit.app
import isaacsim.core.version

def run_pipeline():
    # Force Python to use the global modules
    global omni, rep, simulation_app

    if not args.usd_path:
        print("Error: No USD path provided")
        return

    # Open Stage
    print(f"Opening Stage: {args.usd_path}")
    omni.usd.get_context().open_stage(args.usd_path)

    # Allow time for the stage to load in memory
    for _ in range(20):
        omni.kit.app.get_app().update()
    
    stage = omni.usd.get_context().get_stage()
    if not stage:
        print("Error: Failed to load stage.")
        return
        
    print("Stage loaded and updated")

    # --- Start Semantics and Replicator logic ---
    with rep.new_layer():
        print("Starting semantics scan...")
        
        # Traverse through the stage and assign semantic classes based on 'primvars:class'
        for prim in stage.Traverse():
            attr = prim.GetAttribute("primvars:class")
            if attr.IsValid() and attr.HasValue():
                val = attr.Get()
                class_name = str(val[0]) if hasattr(val, '__iter__') and not isinstance(val, str) else str(val)
                prim_path = prim.GetPath().pathString
                
                with rep.get.prims(path_pattern=prim_path):
                    rep.modify.semantics([('class', class_name)])
                
                print(f"Success: Added '{class_name}' to '{prim_path}'")

        print("Semantic Process Finished!")
    
        print("Building Replicator Graph...")
        
        # Setup Camera and Render Product
        camera = rep.create.camera(position=(25, 25, 25), look_at=(0, 0, 0))
        render_product = rep.create.render_product(camera, (1024, 1024))
        
        # Add basic ambient lighting
        distance_light = rep.create.light(rotation=(315, 0, 0), intensity=3000, light_type="distant")

        for _ in range(10):
            simulation_app.update()
        
        # Register a randomizer for sphere lights to create lighting variations
        def sphere_lights(num):
            lights = rep.create.light(
                light_type="Sphere",
                temperature=rep.distribution.normal(6500, 500),
                intensity=rep.distribution.normal(35000, 5000),
                position=rep.distribution.uniform((-300, -300, -300), (300, 300, 300)),
                scale=rep.distribution.uniform(50, 100),
                count=num
            )
            print("Frame initialized with random lights")
            return lights.node
        rep.randomizer.register(sphere_lights)
        
        # Register a randomizer to scatter and rotate shapes
        def get_shapes():
            shapes = rep.get.prims(path_pattern="/World/Layers_Version_1/SHAPES.*")
            with rep.create.group([shapes]):
                rep.modify.pose(
                    position=rep.distribution.uniform((-5, -5, -5), (5, 5, 5)),
                    rotation=rep.distribution.uniform((0, 0, 0), (360, 360, 360)),
                    scale=rep.distribution.uniform(0.5, 3)
                )
            return shapes.node
        rep.randomizer.register(get_shapes)
    
        print("Synchronizing Render Product with the GPU...")
        print(f"Max execs: {args.execs}")
        
        # Trigger the randomizers on each frame
        with rep.trigger.on_frame(max_execs=args.execs):
            print("Processing Frame")
            rep.randomizer.sphere_lights(10)
            rep.randomizer.get_shapes()
            with camera:
                rep.modify.pose(position=rep.distribution.uniform((-15, -15, 5), (15, 15, 15)), look_at=(0,0,0))
 
        # Writer setup - Output synthetic dataset
        print("Setting up BasicWriter")
        writer = rep.WriterRegistry.get("BasicWriter")
        writer.initialize(
            output_dir=r"<YOUR_DATASET_RAW_DIR>", 
            rgb=True, 
            bounding_box_2d_tight=True
        )
        writer.attach([render_product])

        print("Warming up the GPU and syncing buffers...")
        for _ in range(20):
            omni.kit.app.get_app().update()
        
        # Run Replicator Orchestrator
        print("Executing Replicator Orchestrator...")
        rep.orchestrator.run()

        # Stay alive loop: Wait for Replicator to finish the defined number of frames
        while omni.kit.app.get_app().is_running():
            if rep.orchestrator.get_status() == rep.Status.STOPPED:
                print("Replicator execution finished.")
                break
            omni.kit.app.get_app().update()

        while True:
            omni.kit.app.get_app().update()
            status = rep.orchestrator.get_status()
            if status == rep.Status.STOPPED:
                print("Replicator execution reached the end (STOPPED).")
                break
            elif status == rep.Status.ERROR:
                print("Replicator execution failed.")
                break
        
        for _ in range(10):
            omni.kit.app.get_app().update()

    print("Closing SimulationApp...")
    simulation_app.close()
    print("Process Complete!")

if __name__ == "__main__":
    run_pipeline()