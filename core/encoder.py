"""
Video encoding functionality for Media Downloader App
"""

import os
import sys
import json
import subprocess
from pathlib import Path
from queue import Queue
from typing import Optional, Callable, Dict, Any

from .oslayer import exe_name, no_window_kwargs


def bundled_binaries_dir() -> Optional[str]:
    """Folder holding bundled ffmpeg/ffprobe/deno in a frozen build; None when running from source.

    PyInstaller's sys._MEIPASS is Contents/Frameworks in the Qt .app and the
    _internal folder of the headless engine build, so one lookup covers both.
    """
    if not getattr(sys, 'frozen', False):
        return None
    meipass = getattr(sys, '_MEIPASS', None)
    if meipass:
        return meipass
    # Older layout guess: Contents/MacOS/<exe> -> Contents/Frameworks
    return os.path.join(os.path.dirname(os.path.dirname(sys.executable)), 'Frameworks')


def get_ffmpeg_bin() -> str:
    """Return the absolute path to ffmpeg, whether running from source or a bundled app."""
    folder = bundled_binaries_dir()
    return os.path.join(folder, exe_name('ffmpeg')) if folder else 'ffmpeg'


def get_ffprobe_bin() -> str:
    """Return the absolute path to ffprobe, whether running from source or a bundled app."""
    folder = bundled_binaries_dir()
    return os.path.join(folder, exe_name('ffprobe')) if folder else 'ffprobe'


def get_ffmpeg_dir() -> Optional[str]:
    """
    Return the directory containing ffmpeg/ffprobe for yt-dlp's ffmpeg_location option.
    Returns None in dev (yt-dlp uses PATH), absolute dir path when bundled.
    """
    return bundled_binaries_dir()

from .events import Signal, WorkerThread

from .metadata import embed_video_metadata


def detect_video_codec(filepath: str) -> Optional[str]:
    """
    Detect the video codec of an actual file using ffprobe.

    Returns the codec name (e.g. 'vp9', 'h264', 'av1') or None on failure.
    """
    ffprobe = get_ffprobe_bin()
    try:
        result = subprocess.run(
            [ffprobe, '-v', 'error', '-select_streams', 'v:0',
             '-show_entries', 'stream=codec_name', '-of', 'csv=p=0', filepath],
            capture_output=True, text=True, timeout=30, **no_window_kwargs()
        )
        codec = result.stdout.strip().lower()
        return codec if codec else None
    except Exception:
        return None


def file_needs_encoding(filepath: str) -> bool:
    """
    Check whether a downloaded file needs VP9/VP8/AV1/Theora → H.264 encoding.

    Uses ffprobe on the actual file, so this is reliable regardless of which
    format yt-dlp selected during download. Theora (.ogg/.ogv, still served by
    some sites as an HTML5 fallback) plays in neither QuickTime nor Premiere.

    Never for a video with a see-through background: H.264 MP4 has no alpha,
    so converting would flatten it. The original is kept as it is.
    """
    codec = detect_video_codec(filepath)
    if codec not in ('vp9', 'vp8', 'av1', 'vp09', 'vp08', 'av01', 'theora'):
        return False
    return not video_has_alpha(filepath)


# Pixel formats with an alpha channel (ProRes 4444, PNG-in-mov, QuickTime Animation…).
_ALPHA_PIX_FMTS = ('yuva', 'rgba', 'argb', 'bgra', 'abgr', 'gbrap', 'ya8', 'ya16')


def video_has_alpha(filepath: str) -> bool:
    """True when the video has a see-through background (an alpha channel).

    Three ways it shows up:
    - VP8/VP9 WebM: the stream is tagged alpha_mode=1 (alpha rides in a side channel,
      so the pixel format still reads yuv420p);
    - HEVC .mov (Apple's "HEVC with Alpha"): an alpha layer declared in the hvcC box,
      which ffprobe doesn't report — see hevc_mov_has_alpha();
    - everything else: a pixel format with an alpha channel.
    """
    ffprobe = get_ffprobe_bin()
    try:
        result = subprocess.run(
            [ffprobe, '-v', 'error', '-select_streams', 'v:0',
             '-show_entries', 'stream=codec_name,pix_fmt:stream_tags=alpha_mode',
             '-of', 'json', filepath],
            capture_output=True, text=True, timeout=30, **no_window_kwargs()
        )
        streams = json.loads(result.stdout or '{}').get('streams') or []
    except Exception:
        return False
    if not streams:
        return False
    stream = streams[0]
    if str((stream.get('tags') or {}).get('alpha_mode', '')).strip() == '1':
        return _webm_alpha_is_used(filepath, stream.get('codec_name'))
    if (stream.get('pix_fmt') or '').startswith(_ALPHA_PIX_FMTS):
        return True
    if stream.get('codec_name') == 'hevc':
        return hevc_mov_has_alpha(filepath)
    return False


def _webm_alpha_is_used(filepath: str, codec: Optional[str]) -> bool:
    """True when a WebM's alpha channel is see-through somewhere in its first seconds.

    Some sites (Apple included) encode every WebM with an alpha channel, even
    ones that are solid all the way through. Those should still be converted,
    so the alpha is decoded and checked rather than trusted. ffmpeg's built-in
    VP9 decoder drops alpha, hence libvpx. If that can't run, trust the tag.
    """
    decoder = 'libvpx' if codec == 'vp8' else 'libvpx-vp9'
    try:
        result = subprocess.run(
            [get_ffmpeg_bin(), '-v', 'error', '-c:v', decoder, '-t', '5', '-i', filepath,
             '-an', '-vf', 'alphaextract,signalstats,metadata=mode=print:file=-',
             '-f', 'null', '-'],
            capture_output=True, text=True, timeout=60, **no_window_kwargs()
        )
    except Exception:
        return True
    minimums = [float(line.split('=', 1)[1]) for line in result.stdout.splitlines()
                if line.startswith('lavfi.signalstats.YMIN=')]
    if result.returncode != 0 or not minimums:
        return True
    return min(minimums) < 250        # 255 is fully opaque; leave room for encoder noise


def _moov_box(f) -> Optional[bytes]:
    """The contents of an mp4/mov file's moov box (its index), or None."""
    f.seek(0, os.SEEK_END)
    file_size = f.tell()
    offset = 0
    while offset + 8 <= file_size:
        f.seek(offset)
        header = f.read(8)
        size = int.from_bytes(header[:4], 'big')
        box_type = header[4:8]
        header_len = 8
        if size == 1:                       # 64-bit size follows
            size = int.from_bytes(f.read(8), 'big')
            header_len = 16
        elif size == 0:                     # runs to the end of the file
            size = file_size - offset
        if size < header_len:
            return None
        if box_type == b'moov':
            if size > 64 * 1024 * 1024:     # no real index is this big
                return None
            return f.read(size - header_len)
        offset += size
    return None


def hevc_mov_has_alpha(filepath: str) -> bool:
    """True for HEVC with Alpha, as Apple's encoders write it.

    The hvcC box (decoder setup) of such a file holds an alpha_channel_info SEI
    message (payload type 165) and a VPS with a second layer — the alpha.
    Either one is enough.
    """
    try:
        with open(filepath, 'rb') as f:
            moov = _moov_box(f)
    except OSError:
        return False
    if not moov:
        return False
    start = moov.find(b'hvcC')
    if start < 0:
        return False
    data = moov[start + 4:]
    try:
        pos = 22                            # skip the fixed part of the record
        num_arrays = data[pos]
        pos += 1
        for _ in range(num_arrays):
            nal_type = data[pos] & 0x3F
            count = int.from_bytes(data[pos + 1:pos + 3], 'big')
            pos += 3
            for _ in range(count):
                length = int.from_bytes(data[pos:pos + 2], 'big')
                nal = data[pos + 2:pos + 2 + length]
                pos += 2 + length
                if nal_type == 32 and len(nal) >= 4:          # VPS
                    max_layers_minus1 = ((nal[2] & 0x03) << 4) | (nal[3] >> 4)
                    if max_layers_minus1 > 0:
                        return True
                if nal_type in (39, 40) and len(nal) >= 3 and nal[2] == 165:   # SEI
                    return True
    except IndexError:
        return False
    return False


class VideoEncoder:
    """
    Handles video encoding operations, particularly encoding to H.264 format.
    """
    
    def __init__(self):
        self.active_process: Optional[subprocess.Popen] = None
        self._cancelled = False
    
    def cancel_encoding(self):
        """Cancel the current encoding operation"""
        self._cancelled = True
        if self.active_process:
            try:
                self.active_process.terminate()
            except:
                pass
    
    def encode_to_h264(
        self, 
        input_path: str, 
        keep_original: bool = False,
        progress_callback: Optional[Callable[[int, str], None]] = None
    ) -> Optional[str]:
        """
        Encode video to H.264 format.
        
        Args:
            input_path: Path to the input video file
            keep_original: Whether to keep the original file after encoding
            progress_callback: Optional callback function that receives (percent, status) updates
            
        Returns:
            str: Path to encoded file if successful, None if failed or cancelled
        """
        try:
            output_path = input_path.rsplit('.', 1)[0] + '_h264.mp4'
            self._cancelled = False

            # Get video duration first for progress calculation
            duration = self._get_video_duration(input_path)
            
            # FFmpeg command for encoding
            cmd = [
                get_ffmpeg_bin(), '-i', input_path,
                '-c:v', 'libx264', '-preset', 'medium', '-crf', '23',
                '-c:a', 'aac', '-b:a', '128k',
                '-progress', 'pipe:1',
                '-nostats',
                '-y',  # Overwrite output
                output_path
            ]
            
            # Start encoding process.
            # stderr is drained on a background thread to avoid pipe-buffer deadlock
            # while we read stdout for progress. Captured so failures are visible.
            import threading
            stderr_lines = []

            self.active_process = subprocess.Popen(
                cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                universal_newlines=True,
                **no_window_kwargs()
            )

            def _drain_stderr(pipe):
                for line in pipe:
                    stderr_lines.append(line)

            stderr_thread = threading.Thread(target=_drain_stderr,
                                             args=(self.active_process.stderr,),
                                             daemon=True)
            stderr_thread.start()

            # Parse ffmpeg progress output
            for line in self.active_process.stdout:
                if self._cancelled:
                    self.active_process.terminate()
                    self.active_process.wait()
                    # Clean up partial file
                    if os.path.exists(output_path):
                        os.remove(output_path)
                    return None
                
                # Parse progress information
                if line.startswith('out_time_us='):
                    try:
                        out_us = int(line.split('=')[1])
                        out_seconds = out_us / 1000000
                        
                        if duration and duration > 0 and progress_callback:
                            percent = min(int((out_seconds / duration) * 100), 100)
                            progress_callback(percent, f"Converting... {percent}%")
                    except:
                        pass
            
            # Wait for process to complete, then collect stderr
            self.active_process.wait()
            stderr_thread.join()

            if self.active_process.returncode == 0:
                if not keep_original:
                    os.remove(input_path)
                return output_path
            else:
                # Encoding failed — log ffmpeg's stderr so the cause is visible
                error_output = ''.join(stderr_lines).strip()
                print(f"[encoder] ffmpeg failed (exit {self.active_process.returncode})")
                if error_output:
                    print(f"[encoder] ffmpeg stderr:\n{error_output}")
                return None
                
        except Exception as e:
            print(f"Encoding error: {e}")
            return None
        finally:
            self.active_process = None
    
    def _get_video_duration(self, video_path: str) -> Optional[float]:
        """
        Get video duration using ffprobe.
        
        Args:
            video_path: Path to the video file
            
        Returns:
            float: Duration in seconds, or None if unable to determine
        """
        try:
            probe_cmd = [
                get_ffprobe_bin(), '-v', 'error',
                '-show_entries', 'format=duration', 
                '-of', 'json', 
                video_path
            ]
            
            probe_result = subprocess.run(probe_cmd, capture_output=True, text=True, **no_window_kwargs())
            
            if probe_result.returncode == 0:
                probe_data = json.loads(probe_result.stdout)
                return float(probe_data['format']['duration'])
        except:
            pass
        
        return None


# Convenience function for simple encoding operations
def encode_video_to_h264(
    input_path: str,
    keep_original: bool = False,
    progress_callback: Optional[Callable[[int, str], None]] = None
) -> Optional[str]:
    """
    Convenience function to encode a video to H.264.

    Args:
        input_path: Path to input video file
        keep_original: Whether to keep the original file
        progress_callback: Optional progress callback function

    Returns:
        str: Path to encoded file if successful, None otherwise
    """
    encoder = VideoEncoder()
    return encoder.encode_to_h264(input_path, keep_original, progress_callback)


class EncodingWorker(WorkerThread):
    """
    Worker thread for encoding videos in parallel with downloads.
    Processes encoding jobs from a queue while downloads continue.
    """
    # Signals for UI updates
    encoding_started = Signal(str)  # download_id
    encoding_progress = Signal(str, int, str)  # download_id, percent, status
    encoding_complete = Signal(str, str)  # download_id, final_path
    encoding_error = Signal(str, str)  # download_id, error_message
    encoding_cancelled = Signal(str)  # download_id

    def __init__(self):
        super().__init__()
        self.encoding_queue = Queue()
        self.encoder = VideoEncoder()
        self.cancelled_jobs = set()
        self.current_job_id = None

    def add_job(self, download_id: str, input_path: str, keep_original: bool = False,
                metadata_info: Optional[Dict[str, Any]] = None):
        """
        Add an encoding job to the queue.

        Args:
            download_id: ID of the download this encoding is for
            input_path: Path to the video file to encode
            keep_original: Whether to keep the original file after encoding
            metadata_info: Optional dict with metadata_option, info (yt-dlp), and source_url
        """
        job = {
            'download_id': download_id,
            'input_path': input_path,
            'keep_original': keep_original,
            'metadata_info': metadata_info or {}
        }
        self.encoding_queue.put(job)

    def cancel_job(self, download_id: str):
        """Cancel an encoding job (either queued or in progress)"""
        self.cancelled_jobs.add(download_id)
        if self.current_job_id == download_id:
            self.encoder.cancel_encoding()

    def run(self):
        """Main encoding loop - processes jobs from the queue"""
        while True:
            job = self.encoding_queue.get()
            if job is None:
                break  # Shutdown signal

            download_id = job['download_id']
            input_path = job['input_path']
            keep_original = job['keep_original']
            metadata_info = job.get('metadata_info', {})


            # Check if cancelled before starting
            if download_id in self.cancelled_jobs:
                self.cancelled_jobs.discard(download_id)
                self.encoding_cancelled.emit(download_id)
                continue

            self.current_job_id = download_id
            self.encoding_started.emit(download_id)

            # Progress callback for this job
            def progress_callback(percent, status):
                if download_id not in self.cancelled_jobs:
                    self.encoding_progress.emit(download_id, percent, status)

            # Perform encoding
            try:
                encoded_path = self.encoder.encode_to_h264(
                    input_path, keep_original, progress_callback
                )

                if download_id in self.cancelled_jobs:
                    self.cancelled_jobs.discard(download_id)
                    # If cancelled, use original file if it exists
                    if os.path.exists(input_path):
                        self.encoding_complete.emit(download_id, input_path)
                    else:
                        self.encoding_cancelled.emit(download_id)
                elif encoded_path:
                    # Embed metadata if requested
                    self._embed_metadata_if_requested(encoded_path, metadata_info)
                    self.encoding_complete.emit(download_id, encoded_path)
                else:
                    # Encoding failed - use original file as fallback
                    if os.path.exists(input_path):
                        self._embed_metadata_if_requested(input_path, metadata_info)
                        self.encoding_complete.emit(download_id, input_path)
                    else:
                        self.encoding_error.emit(download_id, "Encoding failed and original file not found")

            except Exception as e:
                # On error, try to use original file
                if os.path.exists(input_path):
                    self.encoding_complete.emit(download_id, input_path)
                else:
                    self.encoding_error.emit(download_id, str(e))

            self.current_job_id = None

    def _embed_metadata_if_requested(self, filepath: str, metadata_info: Dict[str, Any]):
        """
        Embed metadata into video file if embedded metadata is requested.

        Args:
            filepath: Path to the video file
            metadata_info: Dict with metadata_option, info (yt-dlp), and source_url
        """
        metadata_option = metadata_info.get('metadata_option')
        if metadata_option != 'embedded':
            return

        info = metadata_info.get('info')
        source_url = metadata_info.get('source_url', '')

        if not info:
            return

        # Extract metadata from yt-dlp info
        title = info.get('title', 'Downloaded Video')
        description = info.get('description', '')
        uploader = info.get('uploader') or info.get('channel') or info.get('uploader_id')
        # Prefer our source_url (page URL from referrer) over yt-dlp's webpage_url
        # (which for generic/HLS downloads is the CDN URL, not the artist's page)
        webpage_url = source_url or info.get('webpage_url', '')

        # Use title override if provided (for HLS/generic where yt-dlp title is useless)
        title_override = metadata_info.get('title_override')
        if title_override:
            title = title_override

        # Truncate description if too long
        if description and len(description) > 500:
            description = description[:497] + "..."


        try:
            embed_success = embed_video_metadata(
                filepath=filepath,
                source_url=webpage_url,
                title=title,
                description=description,
                uploader=uploader
            )

        except Exception as e:
            import logging
            logging.getLogger(__name__).error(
                f"_embed_metadata_if_requested: unexpected error for {filepath}: {e}", exc_info=True)

    def stop(self):
        """Stop the encoding worker"""
        self.encoder.cancel_encoding()
        self.encoding_queue.put(None)  # Shutdown signal

    def queue_size(self):
        """Return the number of jobs in the queue"""
        return self.encoding_queue.qsize()