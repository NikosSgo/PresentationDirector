import sys, os
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from transcript import build_transcript

def test_build_transcript_maps_words_segments_and_packs_text():
    verbose = {
        "language": "russian",
        "duration": 6.5,
        "segments": [
            {"start": 0.0, "end": 3.2, "text": " Привет мир"},
            {"start": 3.2, "end": 6.5, "text": " Это тест"},
        ],
        "words": [
            {"word": "Привет", "start": 0.1, "end": 0.5},
            {"word": "мир", "start": 0.6, "end": 1.0},
        ],
    }
    t = build_transcript(verbose, fallback_duration=6.5)
    assert t["language"] == "russian"
    assert t["durationSeconds"] == 6.5
    assert t["words"][0] == {"text": "Привет", "start": 0.1, "end": 0.5}
    assert t["segments"][0] == {"start": 0.0, "end": 3.2, "text": "Привет мир"}
    assert t["packedText"].splitlines()[0] == "[00:00] Привет мир"
    assert t["packedText"].splitlines()[1] == "[00:03] Это тест"

def test_build_transcript_without_words_is_segment_only():
    verbose = {"language":"en","duration":2.0,
               "segments":[{"start":0.0,"end":2.0,"text":"hi"}]}
    t = build_transcript(verbose, fallback_duration=2.0)
    assert t["words"] == []
    assert t["segments"][0]["text"] == "hi"
    assert t["packedText"] == "[00:00] hi"

def test_build_transcript_handles_null_words():
    # API returns words: null for non-speech audio — must not crash.
    verbose = {"language": None, "duration": 3.0, "segments": [], "words": None}
    t = build_transcript(verbose, fallback_duration=3.0)
    assert t["words"] == []
    assert t["segments"] == []
    assert t["packedText"] == ""
