<?php

declare(strict_types=1);

// Every piece of copy on the site. Numbers come from the repository:
//   CSS 2.1    full screen baseline of 23 December 2026 (docs/conformance-status.md; every applicable case passes)
//   ES2020     docs/es2020-conformance.md
//   HTML 5.0   full queue run of 24 December 2026 (docs/conformance-status.md and docs/html5-conformance.md)
// Update them together when a release or a new baseline changes the results.

return [
    'meta' => [
        'title' => 'Lite · An HTML, CSS & JavaScript engine written in C#',
        'description' => 'Lite renders HTML, CSS and JavaScript in a native Win32, Cocoa or X11 window, with its own layout '
            . 'engine, SkiaSharp painting and QuickJS scripting. No WebView2, no Chromium: one NuGet package for .NET.',
    ],

    'nav' => [
        ['#why', 'Why Lite'],
        ['#features', 'Features'],
        ['#how', 'How it works'],
        ['#standards', 'Standards'],
        ['#start', 'Get started'],
        ['#faq', 'FAQ'],
    ],

    'hero' => [
        'title' => ['The web platform,', 'rendered natively in C#.'],
        'lede' => 'Lite turns a webpage into a native window. It has its own layout engine, paints with SkiaSharp '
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

                    // Opens a native window (Win32 on Windows, Cocoa on macOS, X11 on Linux)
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
        ['≈ 15 MB', 'added to your app', 'Lite.dll itself is around 1.6 MB'],
        ['3', 'desktop platforms', 'Windows, macOS and Linux, same engine'],
        ['100%', 'of CSS 2.1 and ES2020', 'every applicable case passes (CSS for screen media); HTML 5.0 is at 37%'],
        ['0', 'embedded browsers', 'no WebView2, CEF or Chromium'],
    ],

    // Why Lite: advantages, and a comparison with the usual ways to put HTML in a desktop app.
    // Lite's size is measured from a Release build on win-x64 (Lite.dll ~1.6 MB, litequickjs ~1.2 MB,
    // libSkiaSharp ~9-11 MB, AngleSharp). Third-party figures are deliberately rounded and hedged.
    'why' => [
        'advantages' => [
            ['unlock', 'Open source, all the way down', 'Every stage, from the HTML parser to the pixels, is on GitHub under the MIT license. There is no proprietary runtime, no license fee and no closed binary between your markup and the screen.'],
            ['layers', 'Consistent across operating systems', 'Windows, macOS and Linux run the same layout and painting code, so a page lays out the same way on all three. No juggling WebView2, WebKitGTK and WKWebView quirks per platform.'],
            ['feather', 'Light in size and memory', 'About 15 MB per platform, most of it SkiaSharp’s native renderer; <code>Lite.dll</code> itself is around 1.6 MB. Pages render inside your own process, with no browser, GPU or renderer helper processes.'],
            ['box', 'No browser engine inside', 'Lite does not embed or require Chromium, WebKit, Gecko or the WebView2 runtime. Nothing extra to install on the user’s machine, and no engine that updates underneath your app: the version you test is the version you ship.'],
            ['globe', 'Follows web standards', 'Plain HTML, CSS and JavaScript, with no proprietary markup dialect. Conformance is measured against CSS 2.1, Test262 and the Web Platform Tests, so the same UI also runs in any browser.'],
            ['puzzle', 'Embeddable', 'One NuGet package that runs in your .NET process. No IPC bridge, no separate runtime, and a managed codebase you can step through, extend and debug like the rest of your app.'],
        ],

        // Each cell is [state, text]; state is good, bad, mixed or '' (neutral) and only colours the marker.
        'columns' => ['Lite', 'WebView2', 'Tauri', 'Electron', 'CEF / CefSharp'],
        'rows' => [
            ['What renders the page', [
                ['', 'Lite’s own engine, written in C#'],
                ['', 'Microsoft Edge (Chromium)'],
                ['', 'The OS webview: WebView2, WKWebView or WebKitGTK'],
                ['', 'Bundled Chromium, plus Node.js'],
                ['', 'Bundled Chromium'],
            ]],
            ['Browser engine inside', [
                ['good', 'None'],
                ['bad', 'Yes, the shared Evergreen runtime'],
                ['bad', 'Yes, the system’s'],
                ['bad', 'Yes, shipped with every app'],
                ['bad', 'Yes, shipped with every app'],
            ]],
            ['Same engine on every OS', [
                ['good', 'Yes'],
                ['mixed', 'Windows only'],
                ['bad', 'No, a different engine per OS'],
                ['good', 'Yes'],
                ['good', 'Yes'],
            ]],
            ['Added to your app', [
                ['good', '≈ 15 MB'],
                ['mixed', 'Small, but needs the system-wide runtime'],
                ['good', 'A few MB, using the system webview'],
                ['bad', '100 MB or more'],
                ['bad', '100 MB or more'],
            ]],
            ['Processes per window', [
                ['good', 'One: your app'],
                ['bad', 'Several: browser, renderer, GPU'],
                ['bad', 'Several, owned by the webview'],
                ['bad', 'Several: main, renderer, GPU'],
                ['bad', 'Several: browser, renderer, GPU'],
            ]],
            ['Engine version', [
                ['good', 'Pinned with your app'],
                ['mixed', 'Auto-updates, unless you ship a fixed runtime'],
                ['mixed', 'Whatever the OS provides'],
                ['good', 'Pinned per Electron release'],
                ['good', 'Pinned per CEF build'],
            ]],
            ['Open source', [
                ['good', 'Yes, MIT'],
                ['bad', 'No, the runtime is proprietary'],
                ['mixed', 'Framework yes; WebView2 on Windows is not'],
                ['good', 'Yes, MIT'],
                ['good', 'Yes, BSD'],
            ]],
            ['Host language', [
                ['', 'C# and .NET'],
                ['', 'C++, .NET, WinRT'],
                ['', 'Rust'],
                ['', 'JavaScript (Node.js)'],
                ['', 'C/C++, .NET via CefSharp'],
            ]],
            ['Web platform coverage', [
                ['mixed', 'A practical subset, measured'],
                ['good', 'Full, modern Chromium'],
                ['good', 'Full, varies by OS webview'],
                ['good', 'Full, modern Chromium'],
                ['good', 'Full, modern Chromium'],
            ]],
        ],

        'others' => [
            ['Ultralight', 'A lightweight engine built on WebKit’s WebCore with its own GPU renderer. Small and fast, but distributed under a proprietary license with commercial terms.'],
            ['Sciter', 'A compact embeddable engine with its own HTML/CSS implementation. Closed source, and built around Sciter-specific CSS and DOM extensions rather than the standards alone.'],
            ['litehtml', 'An open-source C++ HTML/CSS layout library. No JavaScript or DOM API, and you write the painting and font backend yourself.'],
        ],
    ],

    'features' => [
        ['window', 'Native windows', 'Win32 on Windows, Cocoa on macOS and X11 on Linux, with mouse, keyboard, scrolling, navigation and page transitions. The window is Lite’s own, not a hosted browser control.'],
        ['layout', 'Its own layout engine', 'Block, inline, flex, table, float, absolute and fixed-position layout, calculated by Lite’s <code>BoxEngine</code> and painted with SkiaSharp.'],
        ['brush', 'Real CSS', 'The cascade, selectors, media queries, custom properties, generated content, transforms, transitions and keyframe animations.'],
        ['braces', 'JavaScript and the DOM', 'QuickJS through a native bridge, with DOM APIs, events, timers, promises, <code>fetch</code>, XMLHttpRequest, Web Storage, history and ES modules.'],
        ['image', 'Rich content', 'Forms with validation, inline SVG, Canvas 2D, images and iframes, plus audio and video on Windows, macOS and Linux through the optional LibVLC backend in <code>Lite.Media</code>.'],
        ['shield', 'Measured against the standards', 'Unit, Web Platform Test, CSS 2.1, Test262 and Acid harnesses live in the repository, and compatibility gates run in CI.'],
    ],

    'steps' => [
        ['Parser', 'Load & parse', 'Documents, stylesheets, scripts and modules are fetched and parsed with Lite’s patched AngleSharp forks.'],
        ['StyleResolver', 'Resolve styles', 'The cascade is resolved into Lite’s layout tree and reapplied whenever the DOM changes.'],
        ['BoxEngine', 'Lay out', 'Block, inline, flex, table, float and positioned boxes are measured and placed.'],
        ['Drawer', 'Paint', 'The tree becomes a SkiaSharp bitmap plus hit regions, shown in a Win32, Cocoa or X11 window.'],
    ],
    'stack' => ['C#', '.NET 6–10', 'AngleSharp', 'SkiaSharp', 'QuickJS', 'LibVLC', 'Win32', 'Cocoa', 'X11'],
    'pipeline' => <<<'TXT'
        URL -> resource loading -> HTML/CSS parsing -> style resolution
            -> layout tree -> box layout -> SkiaSharp painting -> Win32 / Cocoa / X11 window

        JavaScript -> DOM mutation/event -> style and layout invalidation -> repaint
        TXT,

    'standards' => [
        [
            'name' => 'HTML 5.0',
            'status' => 'In progress',
            'done' => false,
            'main' => new Conformance('Reviewed WPT cases accepted', 'executed cases', 2726, 7342, 'docs/html5-conformance.md'),
            'more' => [],
            'text' => 'Targets the 2014 W3C Recommendation. The parser is checked against the html5lib tokenizer and tree-construction corpora.',
        ],
        [
            'name' => 'CSS 2.1',
            'status' => 'Complete for screen',
            'done' => true,
            'main' => new Conformance('Official CSS 2.1 suite', 'applicable screen cases', 8978, 8978, 'docs/css21-conformance-plan.md'),
            'more' => [
                new Conformance('WPT css/CSS2', 'applicable screen cases', 8813, 8813, 'docs/css21-conformance-plan.md'),
            ],
            'text' => 'Every applicable screen case passes a machine check. Not covered: print, 73 defective tests, 4 that no machine can judge and 444 of optional behaviour. One known deviation: the outer edge of a collapsed table follows browsers, not section 17.6.2.',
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
    ],

    'requirements' => 'Lite runs on Windows x64, macOS (arm64 or x64), or Linux x64 with an X11 display (Wayland desktops work through XWayland), '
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
            'No. HTML and CSS are parsed with patched forks of AngleSharp, layout is Lite’s own <code>BoxEngine</code>, painting is SkiaSharp and JavaScript runs in QuickJS. The window is a plain Win32, Cocoa or X11 window.',
        ],
        [
            'Which platforms are supported?',
            'Windows x64, macOS (arm64 or x64), and Linux x64 with an X11 display; Wayland desktops work through XWayland. On macOS, Lite talks to AppKit and CoreGraphics directly, with native <code>NSWindow</code>, <code>NSAlert</code> and <code>NSOpenPanel</code>. On Linux, Lite talks to <code>libX11.so.6</code> directly, and uses <code>zenity</code> or <code>kdialog</code> when installed for the file picker and <code>alert()</code>.',
        ],
        [
            'Can it open local HTML files?',
            'Lite renders HTTP and HTTPS URLs, so serve local pages over HTTP. The example project includes a small static-file server for exactly that.',
        ],
        [
            'Does it play audio and video?',
            'Yes, through the optional <code>Lite.Media</code> LibVLC backend on Windows, macOS and Linux: the bundled LibVLC package on Windows, or the system <code>libvlc</code> on Linux and macOS. Without it, media elements run on a simulated timeline.',
        ],
        [
            'How complete is it?',
            'Lite is experimental (v' . Site::VERSION . '). ES2020 support is complete, CSS 2.1 passes every applicable screen case of the official suite and of the Web Platform Tests, and HTML 5.0 work is ongoing. The <a href="' . e(Site::repo('docs/conformance-status.md')) . '">conformance status</a> has the details, including what is excluded.',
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
