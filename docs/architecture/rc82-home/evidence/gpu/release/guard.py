import importlib.util,pathlib,os,sys
root=pathlib.Path(sys.argv[1]);guardfile=pathlib.Path(__file__).resolve().parents[4]/'rc7-company/evidence/gpu/run_gpu.py'
spec=importlib.util.spec_from_file_location('guard',guardfile);guard=importlib.util.module_from_spec(spec);spec.loader.exec_module(guard)
guard.run_guarded([root/'bin/PackageProbe.exe',sys.argv[2],root/'run'],'package',root,os.environ.copy())
