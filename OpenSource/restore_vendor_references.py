#!/usr/bin/env python3
"""Switch the public project back to the third-party packages, once you have imported them.

    python3 OpenSource/restore_vendor_references.py            # after importing the packages
    python3 OpenSource/restore_vendor_references.py --undo     # back to the vendor-free fallbacks

The public repository was published without the paid Asset Store packages listed in
OpenSource/publish-exclude.txt, so some of our files were adjusted to work without them (fallback
shaders and textures, removed renderer features, vendor scripting defines, a placeholder practice dummy).
OpenSource/RestoreVendorReferences.patch restores the optional vendor references with `git apply`.
The `--undo` option reverses it. Import the packages first (see DEVELOP.md), close Unity, run this script,
reopen Unity, then run Tools > Vendor Patches > Apply All.
"""
import os, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
PATCH = os.path.join(HERE, "RestoreVendorReferences.patch")


def main():
    undo = "--undo" in sys.argv[1:]
    if not os.path.exists(PATCH):
        sys.exit("No RestoreVendorReferences.patch here: this is the private repository, which keeps the "
                 "original references (nothing to restore).")
    if not undo:
        vendors = [l.strip() for l in open(os.path.join(HERE, "publish-exclude.txt"))
                   if l.strip() and not l.startswith("#")]
        # Amplify remains excluded from publishing but is no longer used by the prefabs.
        missing = [v for v in vendors
                   if v != "Assets/AmplifyImpostors" and not os.path.exists(os.path.join(ROOT, v))]
        if missing:
            print("These third-party packages are not in the project yet:")
            for m in missing:
                print("  - " + m)
            print("Files that refer to them will show missing scripts/shaders. Continue anyway? [y/N] ", end="")
            if input().strip().lower() != "y":
                sys.exit(1)
    git = ["git", "-C", ROOT]
    if os.name == "nt":
        git += ["-c", "core.longpaths=true"]
    options = ["--whitespace=nowarn"] + (["--reverse"] if undo else []) + [PATCH]
    check = subprocess.run(git + ["apply", "--check"] + options, capture_output=True, text=True)
    if check.returncode != 0:
        sys.exit("The patch does not apply cleanly (already applied, or files changed since publishing):\n"
                 + check.stderr[:3000])
    subprocess.run(git + ["apply"] + options, check=True)
    print("Vendor-free adjustments removed." if not undo else "Vendor-free adjustments re-applied.")
    if not undo:
        print("Next: open the project in Unity and run Tools > Vendor Patches > Apply All.")


if __name__ == "__main__":
    main()
