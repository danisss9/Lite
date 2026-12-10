<?php

declare(strict_types=1);

/**
 * One conformance suite's published result: how many of its cases pass on
 * the build named in content.php. Counts are copied from the repository's
 * reports, never computed here.
 */
final class Conformance
{
    public function __construct(
        public private(set) string $suite,
        public private(set) string $detail,
        public private(set) int $passed,
        public private(set) int $total,
        public private(set) string $doc,
    ) {}

    public float $ratio {
        get => $this->total > 0 ? $this->passed / $this->total : 0.0;
    }

    /** The pass rate for display: "100%" when complete, otherwise one decimal, e.g. "94.0%". */
    public string $label {
        get => $this->passed === $this->total
            ? '100%'
            : number_format(100 * $this->ratio, 1) . '%';
    }

    /** "8,497 of 9,039". */
    public string $counts {
        get => number_format($this->passed) . ' of ' . number_format($this->total);
    }

    /** The document on GitHub that explains the suite and its scope. */
    public string $url {
        get => Site::repo($this->doc);
    }

    /** Bar length as a percentage of the plot width. */
    public string $width {
        get => number_format(100 * $this->ratio, 2, '.', '') . '%';
    }
}
