"""
Anonymous error reporting via Discord webhook.
Only called explicitly when the user clicks "Send Report".
"""

import re
import requests
from version import __version__

DISCORD_WEBHOOK_URL = (
    "https://discord.com/api/webhooks/1474267001865240578/"
    "HJ2qkIF_-aHntsVYzhFx8Whp9Y5d0w6HtrVLVK4fi4EloDmomcX4-I4WtSvYPfEMSB4n"
)

_FIELD_LIMIT = 1024  # Discord embed field character limit


def strip_ansi(text: str) -> str:
    """Remove ANSI colour escape codes."""
    return re.sub(r'\x1b\[[0-9;]*m', '', text)


def redact_paths(text: str) -> str:
    """Replace OS usernames in file paths with [user]."""
    text = re.sub(r'/Users/[^/\s]+/', '/Users/[user]/', text)
    # Any drive letter; the class stops at the next backslash or whitespace.
    text = re.sub(r'([A-Za-z]):\\Users\\[^\\\s]+\\', r'\1:\\Users\\[user]\\', text, flags=re.IGNORECASE)
    return text


# Plain-English lines for the failures people hit most. Checked in order against
# the raw error text (case-insensitive); the first match wins.
FRIENDLY_ERRORS = (
    ('cookies database', "Instagram needs your Firefox login, and dlwithit couldn't find it"),
    ('empty media response', "Instagram sent nothing back — the post may be private or removed"),
    ('DRM protected', "This video is copy-protected (DRM) and can't be downloaded"),
    ('No video formats found', "The site didn't offer a downloadable video"),
    ('Unsupported URL', "No downloadable video found on this page"),
    ('only works when logged-in', "This video needs you to be logged in"),
    ('login required', "This video needs you to be logged in"),
    ('Sign in to confirm', "YouTube wants a sign-in for this video"),
    ('Private video', "This video is private"),
    ('This video is unavailable', "This video is unavailable"),
    ('Video unavailable', "This video is unavailable"),
    ('not available in your country', "This video isn't available in your region"),
    ('geo restrict', "This video isn't available in your region"),
    ('HTTP Error 404', "Not found (404) — the link may have expired"),
    ('HTTP Error 403', "The site refused the download (403)"),
    ('HTTP Error 401', "The site refused the download (401)"),
    ('HTTP Error 429', "The site is rate-limiting downloads — try again later"),
    ('Read timed out', "The site stopped responding — try again"),
    ('No space left on device', "Your disk is full"),
    ('The site sent a web page instead of the video file', "The site sent a web page, not the video — reload and retry"),
    ('The download stopped early', "The download stopped early — try again"),
    ('IncompleteRead', "The download stopped early — try again"),
    ("Couldn't find the video file for this animation", "Couldn't find this animation's file — reload the page and retry"),
)


def summarize_error(raw_error: str, limit: int = 55) -> str:
    """One-line summary of a yt-dlp/requests error, for a download row."""
    lowered = (raw_error or '').lower()
    for needle, friendly in FRIENDLY_ERRORS:
        if needle.lower() in lowered:
            return friendly
    clean = strip_ansi(raw_error or '')
    # yt-dlp errors always contain an 'ERROR: ...' line — extract just that
    for line in clean.splitlines():
        found = re.search(r'\bERROR:\s*(.*)', line)
        if found:
            msg = found.group(1).strip()
            msg = re.sub(r'^\[[^\]]+\]\s*', '', msg)   # strip [extractor] prefix
            msg = re.sub(r'https?://\S+', 'URL', msg)  # shorten URLs
            return msg[:limit] + '\u2026' if len(msg) > limit else msg
    # Fallback: collapse whitespace, strip verbose exception prefixes
    clean = ' '.join(clean.split())
    clean = re.sub(r'(Exception Type|Error Message|Traceback)[^:]*:\s*', '', clean)
    return clean[:limit] + '\u2026' if len(clean) > limit else clean


def clean_error_text(text: str) -> str:
    """Strip ANSI codes and redact user paths — the full text, not summarised."""
    return redact_paths(strip_ansi(text))


def _split_fields(label: str, text: str) -> list:
    """Split text into one or more embed fields respecting Discord's 1024-char limit."""
    if len(text) <= _FIELD_LIMIT:
        return [{"name": label, "value": text, "inline": False}]

    # Split into chunks; cap at 3 parts (~3 KB) to stay well inside embed limits
    chunks = []
    remaining = text
    while remaining and len(chunks) < 3:
        chunks.append(remaining[:_FIELD_LIMIT])
        remaining = remaining[_FIELD_LIMIT:]
    if remaining:
        chunks[-1] = chunks[-1][:_FIELD_LIMIT - 14] + "\n… [truncated]"

    total = len(chunks)
    return [
        {"name": f"{label} ({i + 1}/{total})", "value": chunk, "inline": False}
        for i, chunk in enumerate(chunks)
    ]


def send_error_report(error_type: str, error_message: str, url: str) -> bool:
    """Send an anonymous error report to the Discord webhook.

    Sends the full error text (ANSI-stripped, paths redacted) so developers
    get actionable information. Returns True on HTTP 204, False otherwise.
    """
    try:
        from urllib.parse import urlparse
        domain = urlparse(url).netloc or "Unknown"
    except Exception:
        domain = "Unknown"

    safe_url = redact_paths(url) if url else "No URL"
    clean_msg = clean_error_text(error_message) if error_message else "No message"

    fields = _split_fields("Error Details", clean_msg)
    fields += [
        {"name": "URL", "value": safe_url[:_FIELD_LIMIT], "inline": False},
        {"name": "Domain", "value": domain, "inline": True},
        {"name": "App Version", "value": __version__, "inline": True},
    ]

    embed = {
        "title": f"Error Report: {error_type}",
        "color": 15158332,  # red
        "fields": fields,
        "footer": {"text": "dlwithit Error Report"},
    }

    try:
        response = requests.post(
            DISCORD_WEBHOOK_URL, json={"embeds": [embed]}, timeout=10
        )
        return response.status_code == 204
    except Exception as e:
        print(f"[error_reporter] Failed to send report: {e}")
        return False
