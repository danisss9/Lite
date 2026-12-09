<?php
/** @var array $c */

foreach (['hero', 'stats', 'features', 'how', 'standards', 'start', 'faq', 'cta'] as $section) {
    view('sections/' . $section, ['c' => $c]);
}
