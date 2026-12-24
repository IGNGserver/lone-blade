"""Exercise the production spatial and Sim sources together via the Gate A build."""
from pathlib import Path
import os
import runpy
import shutil
import tempfile

here = Path(__file__).resolve().parent
contracts = here.parent / "contracts"
scratch = Path(os.environ.get("BUILD_SCRATCH_ROOT") or Path.home() / ".build").resolve()
if scratch == here.parents[1] or here.parents[1] in scratch.parents:
    raise SystemExit("Use scratch outside the workspace")
scratch.mkdir(parents=True, exist_ok=True)
if shutil.disk_usage(scratch).free < 20 * 1024**3:
    raise SystemExit("Need 20 GiB free in scratch")
build = runpy.run_path(str(contracts / "verify.py"))["run"]
with tempfile.TemporaryDirectory(dir=scratch, prefix="mechanisms-") as work:
    build(Path(work), "MechanismTests", here, [contracts / "fixtures/v3"], "Sim")
