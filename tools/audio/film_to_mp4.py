"""Turns the film of tools/fight_film.gd into a small MP4, with the ffmpeg inside Blender.

  pwsh -NoProfile -File tools/blender.ps1 -Script tools/audio/film_to_mp4.py
"""
import pathlib
import bpy

FILM = pathlib.Path(__file__).resolve().parents[2] / "artifacts/sound/fight.avi"
scene = bpy.context.scene
editor = scene.sequence_editor_create()
strips = editor.strips
picture = strips.new_movie("picture", str(FILM), 1, 1)
strips.new_sound("sound", str(FILM), 2, 1)
scene.frame_end = int(picture.frame_final_duration)
scene.render.fps = 30
scene.render.resolution_x, scene.render.resolution_y = 1280, 720
scene.render.resolution_percentage = 100
scene.view_settings.view_transform = "Standard"
picture.transform.scale_x = picture.transform.scale_y = 1280 / picture.elements[0].orig_width
settings = scene.render.image_settings
if "media_type" in settings.bl_rna.properties: settings.media_type = "VIDEO"
settings.file_format = "FFMPEG"
output = scene.render.ffmpeg
output.format, output.codec, output.audio_codec = "MPEG4", "H264", "AAC"
output.audio_bitrate = 160
output.constant_rate_factor = "LOW"
scene.render.filepath = str(FILM.with_suffix(".mp4"))
bpy.ops.render.render(animation=True)
print("FILM_DONE", FILM.with_suffix(".mp4").stat().st_size)
