import omni.replicator.core as rep

# 1. CLEANUP: Stop any ghost process that may have been stuck before
# rep.orchestrator.stop()

with rep.new_layer():
    
    # 2. CORRECTED CAMERA: Tell it exactly where to look (at the world center)
    camera = rep.create.camera(position=(25, 25, 25), look_at=(0, 0, 0))
    render_product = rep.create.render_product(camera, (1024, 1024))
    distance_light = rep.create.light(rotation=(315, 0, 0), intensity=3000, light_type="distant")
    
    def sphere_lights(num):
        lights = rep.create.light(
            light_type="Sphere",
            temperature=rep.distribution.normal(6500, 500),
            intensity=rep.distribution.normal(35000, 5000),
            position=rep.distribution.uniform((-300, -300, -300), (300, 300, 300)),
            scale=rep.distribution.uniform(50, 100),
            count=num
        )
        return lights.node
    rep.randomizer.register(sphere_lights)
        
    def get_shapes():
        shapes = rep.get.prims(path_pattern="/World/Layers_Version_1/SHAPES.*")
        mats = rep.get.materials(path_pattern="/World.*")
        with rep.create.group([shapes]):
            rep.randomizer.materials(mats)
            rep.modify.pose(
                position=rep.distribution.uniform((-5, -5, -5), (5, 5, 5)),
                rotation=rep.distribution.uniform((0, 0, 0), (360, 360, 360)),
                scale=rep.distribution.uniform(0.1, 2)
           )
        return shapes.node
    rep.randomizer.register(get_shapes)
    
    with rep.trigger.on_frame(max_execs=100):
        rep.randomizer.sphere_lights(10)
        rep.randomizer.get_shapes()
        with camera:
            rep.modify.pose(position=rep.distribution.uniform((-25, 0, -25), (25, 25, 25)), look_at=(0,0,0))
 
    writer = rep.WriterRegistry.get("BasicWriter")
    
    # 3. ABSOLUTE PATH: Force it to an easy-to-find folder in your C drive
    writer.initialize(output_dir="C:/YOLO_Dataset", rgb=True, bounding_box_2d_tight=True)
    writer.attach([render_product])
    
    # 4. EXECUTE
    rep.orchestrator.run()
    
print("Replicator graph constructed and executing!")


