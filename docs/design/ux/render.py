# SPDX-License-Identifier: LicenseRef-MIT-modified
#
# Makes a PNG of each figure in mockups.html, with Edge: python docs/design/ux/render.py

import pathlib, re, subprocess, tempfile
from concurrent.futures import ThreadPoolExecutor

EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"

folder = pathlib.Path(__file__).resolve().parent
page = folder / "mockups.html"
figures = re.findall(r"^  \['([\w-]+)', (\d+), (\d+),", page.read_text(encoding="utf-8"), re.M)


def render(figure):
    name, width, height = figure
    # Two Edges can't share a profile.
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
        subprocess.run([EDGE, "--headless", "--disable-gpu", "--hide-scrollbars",
                        f"--user-data-dir={profile}", "--force-device-scale-factor=1.5",
                        f"--window-size={width},{height}", f"--screenshot={folder / name}.png",
                        f"{page.as_uri()}#{name}"], check=True, capture_output=True, timeout=60)
    return name


with ThreadPoolExecutor(3) as pool:
    for name in pool.map(render, figures):
        print(name)
