"""Motion Control Studio local CPU hand-landmark worker package.

Invariants:
- Never opens webcam until explicit 'start' command from host.
- Never stores or transmits raw images/frames; outputs only normalized 21-point JSONL.
- Releases camera and exits immediately on 'stop', stdin EOF, or parent termination.
"""

__version__ = "0.1.0"
