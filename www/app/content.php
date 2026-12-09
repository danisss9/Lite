<?php

declare(strict_types=1);

// Every piece of copy on the site. Numbers come from the repository:
//   CSS 2.1    full upstream baseline of 9 December 2026 (commit 3270d8a0)
//   ES2020     docs/es2020-conformance.md
//   HTML 5.0   docs/conformance-status.md and docs/html5-conformance.md
// Update them together when a release or a new baseline changes the results.

return [
    'meta' => [
        'title' => 'Lite · An HTML, CSS & JavaScript engine written in C#',
        'description' => 'Lite renders HTML, CSS and JavaScript in a native Win32 or X11 window, with its own layout '
            . 'engine, SkiaSharp painting and QuickJS scripting. No WebView2, no Chromium: one NuGet package for .NET.',
    ],

    'nav' => [
        ['#features', 'Features'],
        ['#how', 'How it works'],
        ['#standards', 'Standards'],
        ['#start', 'Get started'],
        ['#faq', 'FAQ'],
    ],

    'hero' => [
        'title' => ['The web platform,', 'rendered natively in C#.'],
        'lede' => 'Lite turns a URL into a native Win32 or X11 window. It has its own layout engine, paints with SkiaSharp '
            . 'and runs JavaScript in QuickJS, so there is no WebView2, Chromium or Electron inside: just a NuGet package.',
        'command' => 'dotnet add package ' . Site::PACKAGE,
        'note' => 'Experimental: Lite implements a practical subset of the web platform and is not a replacement for a production browser.',
        'tabs' => [
            [
                'id' => 'cs',
                'label' => 'Program.cs',
                'lang' => 'cs',
                'code' => <<<'CS'
                    using Lite;

                    // Opens a native window (Win32 on Windows, X11 on Linux)
                    // and renders the page with Lite's own engine.
                    var window = new BrowserWindow(
                        url: "https://example.com",
                        title: "My Lite App",
                        width: 1024,
                        height: 768);

                    // Loads the document, creates the window and runs the
                    // message loop until the window closes.
                    window.Run();
                    CS,
            ],
            [
                'id' => 'sh',
                'label' => 'terminal',
                'lang' => 'sh',
                'code' => <<<'SH'
                    $ dotnet new console -o HelloLite
                    $ cd HelloLite
                    $ dotnet add package danisss9.Lite
                    $ dotnet run    # opens https://example.com in a native window

                    $ git clone https://github.com/danisss9/Lite
                    $ cd Lite/Lite.Example
                    $ dotnet run    # the gallery: layout, forms, SVG, Canvas, media
                    SH,
            ],
            [
                'id' => 'shot',
                'label' => 'screenshot',
                'image' => 'assets/img/lite-example.png',
                'width' => 1000,
                'height' => 750,
                'alt' => 'The Lite.Example gallery rendered by Lite in a native window',
            ],
        ],
        'caption' => 'The screenshot is the Lite.Example gallery, rendered by Lite itself.',
    ],

    'stats' => [
        ['94%', 'of the official CSS 2.1 suite', '8,497 of 9,039 tests pass'],
        ['100%', 'of required ES2020 Test262 runs', '67,235 executions pass'],
        ['3 / 3', 'Acid render checks', 'Acid1 and Acid2, gated in CI'],
        ['0', 'embedded browsers', 'no WebView2, CEF or Chromium'],
    ],

    'features' => [
        ['window', 'Native windows', 'Win32 on Windows and X11 on Linux, with mouse, keyboard, scrolling, navigation and page transitions. The window is Lite’s own, not a hosted browser control.'],
        ['layout', 'Its own layout engine', 'Block, inline, flex, table, float, absolute and fixed-position layout, calculated by Lite’s <code>BoxEngine</code> and painted with SkiaSharp.'],
        ['brush', 'Real CSS', 'The cascade, selectors, media queries, custom properties, generated content, transforms, transitions and keyframe animations.'],
        ['braces', 'JavaScript and the DOM', 'QuickJS through a native bridge, with DOM APIs, events, timers, promises, <code>fetch</code>, XMLHttpRequest, Web Storage, history and ES modules.'],
        ['image', 'Rich content', 'Forms with validation, inline SVG, Canvas 2D, images and iframes, plus audio and video through the optional LibVLC backend in <code>Lite.Media</code>.'],
        ['shield', 'Measured against the standards', 'Unit, Web Platform Test, CSS 2.1, Test262 and Acid harnesses live in the repository, and compatibility gates run in CI.'],
    ],

    'steps' => [
        ['Parser', 'Load & parse', 'Documents, stylesheets, scripts and modules are fetched and parsed with Lite’s patched AngleSharp forks.'],
        ['StyleResolver', 'Resolve styles', 'The cascade is resolved into Lite’s layout tree and reapplied whenever the DOM changes.'],
        ['BoxEngine', 'Lay out', 'Block, inline, flex, table, float and positioned boxes are measured and placed.'],
        ['Drawer', 'Paint', 'The tree becomes a SkiaSharp bitmap plus hit regions, shown in a Win32 or X11 window.'],
    ],
    'stack' => ['C#', '.NET 6–10', 'AngleSharp', 'SkiaSharp', 'QuickJS', 'LibVLC', 'Win32', 'X11'],
    'pipeline' => <<<'TXT'
        URL -> resource loading -> HTML/CSS parsing -> style resolution
            -> layout tree -> box layout -> SkiaSharp painting -> Win32 / X11 window

        JavaScript -> DOM mutation/event -> style and layout invalidation -> repaint
        TXT,

    'standards' => [
        [
            'name' => 'CSS 2.1',
            'status' => 'In progress',
            'done' => false,
            'main' => new Conformance('Official CSS 2.1 suite', 'screen media', 8497, 9039, 'docs/css21-conformance-plan.md'),
            'more' => [
                new Conformance('WPT css/CSS2', 'Web Platform Tests', 8244, 8904, 'docs/css21-conformance-plan.md'),
            ],
            'text' => 'Every case is routed to a verdict: reftest twin, a machine check of its stated pass condition, or a reviewed exclusion.',
        ],
        [
            'name' => 'ECMAScript 2020',
            'status' => 'Complete',
            'done' => true,
            'main' => new Conformance('Required Test262 executions', 'pinned corpus', 67235, 67235, 'docs/es2020-conformance.md'),
            'more' => [
                new Conformance('Browser host suite', 'host obligations', 20, 20, 'docs/es2020-conformance.md'),
            ],
            'text' => 'All 2,115 ECMA-262 11th edition clauses are reviewed, and the verdict is enforced in CI and on every NuGet release.',
        ],
        [
            'name' => 'HTML 5.0',
            'status' => 'In progress',
            'done' => false,
            'main' => new Conformance('Reviewed WPT cases accepted', 'executed cases', 1648, 7743, 'docs/html5-conformance.md'),
            'more' => [],
            'text' => 'Targets the 2014 W3C Recommendation. The parser is checked against the html5lib tokenizer and tree-construction corpora.',
        ],
    ],

    'requirements' => 'Lite runs on Windows x64, or Linux x64 with an X11 display (Wayland desktops work through XWayland), '
        . 'and supports .NET 6, 7, 8, 9 and 10.',
    'startSteps' => [
        ['Create a project', 'Any console app on .NET 6 or newer works.', 'dotnet new console -o HelloLite'],
        ['Add Lite', 'Installs the engine and its native QuickJS bridge from NuGet.', 'dotnet add package ' . Site::PACKAGE],
        ['Open a window', 'Put the <code>BrowserWindow</code> sample in <code>Program.cs</code>, then run it.', 'dotnet run'],
    ],
    'docs' => [
        ['README.md', 'README', 'Overview, requirements, API and architecture'],
        ['CHANGELOG.md', 'Changelog', 'Every release since 0.0.7'],
        ['docs/conformance-status.md', 'Conformance status', 'All three standards tracks at a glance'],
        ['docs/css21-conformance-plan.md', 'CSS 2.1', 'Plan, baselines and progress log'],
        ['docs/es2020-conformance.md', 'ES2020', 'Full-support evidence and how to reproduce it'],
        ['docs/html5-conformance.md', 'HTML 5.0', 'Implementation status and the remaining work'],
        ['Lite.Example/', 'Example gallery', 'Typography, layout, forms, SVG, Canvas and media'],
        ['Lite.QuickJs/README.md', 'QuickJS bridge', 'How the native JavaScript engine is built'],
    ],

    'faq' => [
        [
            'Is Lite a replacement for Chrome or Firefox?',
            'No. Lite implements a practical subset of the web platform, and arbitrary websites should not be expected to render exactly as they do in Chromium, Firefox or Safari. It fits HTML-driven interfaces you control, and exploring how a browser works.',
        ],
        [
            'Does it embed WebView2, CEF or Chromium?',
            'No. HTML and CSS are parsed with patched forks of AngleSharp, layout is Lite’s own <code>BoxEngine</code>, painting is SkiaSharp and JavaScript runs in QuickJS. The window is a plain Win32 or X11 window.',
        ],
        [
            'Which platforms are supported?',
            'Windows x64, and Linux x64 with an X11 display; Wayland desktops work through XWayland. On Linux, Lite talks to <code>libX11.so.6</code> directly, and uses <code>zenity</code> or <code>kdialog</code> when installed for the file picker and <code>alert()</code>. macOS is not supported.',
        ],
        [
            'Can it open local HTML files?',
            'Lite renders HTTP and HTTPS URLs, so serve local pages over HTTP. The example project includes a small static-file server for exactly that.',
        ],
        [
            'Does it play audio and video?',
            'Yes, through the optional <code>Lite.Media</code> LibVLC backend: the bundled LibVLC package on Windows, or the system <code>libvlc</code> on Linux. Without it, media elements run on a simulated timeline.',
        ],
        [
            'How complete is it?',
            'Lite is experimental (v' . Site::VERSION . '). ES2020 support is complete, CSS 2.1 passes 94% of the official suite, and HTML 5.0 work is ongoing. The <a href="' . e(Site::repo('docs/conformance-status.md')) . '">conformance status</a> has the details, including what is excluded.',
        ],
        [
            'How can I contribute?',
            'Bug reports and focused pull requests are welcome on <a href="' . e(Site::REPO) . '">GitHub</a>. For rendering fixes, include a minimal HTML/CSS/JS reproduction and the smallest relevant regression test.',
        ],
        [
            'What does it cost?',
            'Nothing. Lite is open source under the MIT license.',
        ],
    ],

    'footerLinks' => [
        [Site::REPO, 'GitHub'],
        [Site::NUGET, 'NuGet'],
        [Site::repo('docs/'), 'Docs'],
        [Site::repo('CHANGELOG.md'), 'Changelog'],
        [Site::repo('docs/conformance-status.md'), 'Conformance'],
        [Site::REPO . '/issues', 'Issues'],
        ['mailto:' . Site::EMAIL, 'Contact'],
    ],
];
