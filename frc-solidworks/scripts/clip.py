"""Extract one short, silent local CAD review clip. No network or frame dump."""
import argparse
import pathlib
import re
import subprocess
import shutil

def seconds(t):
    if not re.fullmatch(r"(?:[0-9]+:){0,2}[0-9]+", t):
        raise ValueError(t)
    parts = list(map(int,t.split(":")))
    if any(n>59 for n in parts[1:]):
        raise ValueError(t)
    n=0
    for v in parts:
        n=n*60+v
    return n

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("file",type=pathlib.Path)
    p.add_argument("start",type=seconds,help="seconds, MM:SS or HH:MM:SS")
    p.add_argument("duration",type=int)
    p.add_argument("output",type=pathlib.Path)
    p.add_argument("--fps",type=int,choices=(2,4,8,12),default=4)
    a=p.parse_args()
    src=a.file.resolve()
    dst=a.output.resolve()
    if not src.is_file() or src.suffix.lower() not in {".mp4",".webm",".mov",".mkv"}:
        p.error("Provide an existing local video.")
    if dst.exists() or dst.suffix.lower()!=".mp4" or not dst.parent.is_dir():
        p.error("Choose a new MP4 path in an existing folder.")
    if not 1<=a.duration<=30:
        p.error("Duration must be 1 to 30 seconds.")
    exe=shutil.which("ffmpeg")
    if not exe:
        p.error("ffmpeg was not found on PATH.")
    cmd=[exe,"-nostdin","-v","error","-n","-protocol_whitelist","file","-ss",str(a.start),
         "-threads","2","-i",str(src),"-t",str(a.duration),"-map","0:v:0","-an","-sn","-dn",
         "-map_metadata","-1","-map_chapters","-1","-vf",
         f"fps={a.fps},scale=w='min(iw,1600)':h='min(ih,1000)':force_original_aspect_ratio=decrease:force_divisible_by=2",
         "-c:v","libx264","-threads","2","-preset","veryfast","-crf","18","-pix_fmt","yuv420p",
         "-abort_on","empty_output",str(dst)]
    subprocess.run(cmd,check=True)
    print(f"{dst} | source start {a.start}s | requested {a.duration}s | {a.fps} fps | silent")
if __name__=="__main__":
    main()
