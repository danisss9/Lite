#!/usr/bin/env python3
"""Unit tests of lane J's sentence reading (scripts/css21_pass_conditions/core.py) and the
driver's route-queue yield (scripts/gen_css21_pass_conditions.py).

Run from the repo root:
    python -I scripts/test_css21_pass_conditions_core.py
"""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from css21_pass_conditions.core import classify, pass_sentence, stated_paragraphs, visual_check  # noqa: E402
import gen_css21_pass_conditions as driver  # noqa: E402


def page(body: str) -> str:
    return f'<html><head><title>T</title><style>p {{ color: red; }}</style></head><body>{body}</body></html>'


class PassSentence(unittest.TestCase):
    def test_passes_if_paragraph_wins_over_an_earlier_prerequisite(self):
        # font-052: the first should/must paragraph is a prerequisite, not the condition.
        text = page('<p>Test fonts must be installed for this test: <span>FAIL</span></p>'
                    '<div>User agent\'s default font must be set</div>'
                    '<p>Test passes if there are exactly seven "PASS" words below:</p>')
        self.assertEqual(pass_sentence(text), 'Test passes if there are exactly seven "PASS" words below:')

    def test_should_paragraph_still_states_without_a_passes_if(self):
        self.assertEqual(pass_sentence(page('<p>Intro.</p><p>This text should be green.</p>')),
                         'This text should be green.')

    def test_body_fallback_reads_every_statement(self):
        # bidi-list-001: no <p>; the whole body is the sentence, never one item alone.
        text = page('<ul><li>This list has three items</li><li>And should be right-aligned</li>'
                    '<li>With bullets to the right</li></ul><script>var should = 1;</script>')
        self.assertEqual(pass_sentence(text),
                         'This list has three items And should be right-aligned With bullets to the right')

    def test_body_fallback_needs_a_statement(self):
        self.assertIsNone(pass_sentence(page('<div>Filler Text</div>')))
        # A <style>/<title>/<head> "must" is not page text.
        self.assertIsNone(pass_sentence('<html><head><title>X must Y</title></head><body><div>a</div></body></html>'))

    def test_passes_there_states_the_condition(self):
        # text-decoration-relative-001 drops the "if".
        sentence = pass_sentence(page('<p>Test passes there is an orange line under only the words "Filler Text" below.</p>'))
        self.assertIsNotNone(sentence)
        self.assertEqual(classify(sentence, 'visual', []), 'visual')
        # Prose that merely mentions passing is not a condition.
        self.assertIsNone(pass_sentence(page('<p>The ball passes there quickly.</p>')))

    def test_below_this_line_no_red_is_no_red_only(self):
        self.assertEqual(classify('Below this line there should be no red.', 'selftest', []), 'no-red')
        self.assertEqual(classify('Below this line, there should be no red.', 'selftest', []), 'no-red')
        # A further condition keeps it compound.
        self.assertEqual(classify('Below this line there should be no red and a green box.', 'selftest', []),
                         'compound-no-red')

    def test_stated_paragraphs_counts_each_stating_paragraph(self):
        text = page('<p>This paragraph should have two blue lines directly under it.</p><p>Filler</p>'
                    '<p>This one should have a single thin blue line.</p>')
        self.assertEqual(len(stated_paragraphs(text)), 2)


class MachineRoute(unittest.TestCase):
    def test_check_supersedes(self):
        self.assertIsNotNone(driver.machine_route({'condition': 'visual', 'check': {'kind': 'one-shape'}}, ''))

    def test_no_red_supersedes_only_with_one_stated_paragraph(self):
        one = page('<p>Test passes if there is no red visible on the page.</p><table></table>')
        two = page('<p>Test passes if there is no red visible on the page.</p><p>The box should be wide.</p>')
        self.assertIsNotNone(driver.machine_route({'condition': 'no-red'}, one))
        self.assertIsNone(driver.machine_route({'condition': 'no-red'}, two))

    def test_same_color_supersedes_only_with_the_embedded_pair(self):
        sentence = '<p>Test passes if the two boxes below are the same color.</p>'
        paired = page(sentence + '<div id="div1"></div><div id="reference"></div>')
        unpaired = page(sentence + '<div class="a"></div><div class="b"></div>')
        self.assertIsNotNone(driver.machine_route({'condition': 'same-color'}, paired))
        self.assertIsNone(driver.machine_route({'condition': 'same-color'}, unpaired))

    def test_unchecked_visual_and_manual_never_supersede(self):
        text = page('<p>Test passes if the box is green.</p>')
        self.assertIsNone(driver.machine_route({'condition': 'visual'}, text))
        self.assertIsNone(driver.machine_route({'condition': 'manual'}, text))


class Templates(unittest.TestCase):
    def test_first_line_selector_017_waits_for_the_two_point_hover(self):
        sentence = ('Test passes if "Text sample" becomes white on blue background when the mouse cursor hovers '
                    'over it or hovers over its right-hand side.')
        self.assertIsNone(visual_check(sentence))


if __name__ == '__main__':
    unittest.main()
