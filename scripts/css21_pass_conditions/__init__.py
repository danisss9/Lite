"""The CSS 2.1 stated-pass-condition templates, by route lane (batch 7 judge-file split).

core (lane J) holds the shared vocabulary, the rule registry and the dispatcher; tables (R1),
text (R2), visual (R3), flow (R4) and generated (R5) register their templates with it on import.
scripts/gen_css21_pass_conditions.py is the driver that reads the cases and writes the JSON.
"""
from . import core, flow, generated, tables, text, visual  # noqa: F401  (importing registers the rules)
from .core import classify, pass_sentence, visual_check
from .flow import SCROLLBOX_KINDS

__all__ = ['SCROLLBOX_KINDS', 'classify', 'pass_sentence', 'visual_check']
