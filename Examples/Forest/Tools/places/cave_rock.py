"""Makes the rock of the caves from the terrain's (ambientCG Rock063, CC0): without its moss, so grey, and a little darker. Needs numpy and Pillow; run it from the repo's root."""

import pathlib

import numpy as np
from PIL import Image

ART = pathlib.Path(__file__).resolve().parents[2] / "Assets/Art"

color = np.asarray(Image.open(ART / "Terrain/Rock/Rock063_Color.jpg").convert("RGB")).astype(np.float32) / 255
light = color @ np.array([0.45, 0.35, 0.2], np.float32)
light = (light - light.mean()) * 0.8 + 0.36
rock = light[..., None] * np.array([1.03, 1.0, 0.95], np.float32) + (color - color.mean(axis=2, keepdims=True)) * 0.1
Image.fromarray((np.clip(rock, 0, 1) * 255).astype(np.uint8)).save(ART / "Places/Textures/CaveRock_Color.jpg", quality=92)
