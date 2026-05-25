import omni.usd
import omni.replicator.core as rep
from pxr import Usd

stage = omni.usd.get_context().get_stage()

print("Starting semantics scan...")

with rep.new_layer():
    for prim in stage.Traverse():
        attr = prim.GetAttribute("primvars:class")
        if attr.IsValid() and attr.HasValue():
            val = attr.Get()
            class_name = str(val[0]) if hasattr(val, '__iter__') and not isinstance(val, str) else str(val)
            prim_path = prim.GetPath().pathString
            with rep.get.prims(path_pattern=prim_path):
                rep.modify.semantics([('class', class_name)])
                
            print(f"Success: To the object '{prim_path}' has been added: '{class_name}'")

print("Process Finished!")
