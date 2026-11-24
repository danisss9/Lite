#!/usr/bin/env python3
"""H10 section review applier: writes reviewed classifications into the machine
section index and the backlog's Review column, and obligation inventories into
the shared profile's html5.* requirements.

Protocol (H10, Milestone 5):
- The machine index `Lite.Conformance/Profile/html5-sections.json` keeps its
  structural fields (clause/url/title, hashes, reviewComplete) untouched; this
  script writes only `classification` / `rationale` / `requirementIds` per
  section and validates the same rules `HtmlSectionInventory.Evaluate` enforces
  (rationale required for every reviewed section; requirementIds required;
  user-agent/mixed/profile-excluded sections must map at least one requirement;
  a profile-excluded section must reference an explicitly excluded requirement).
- The backlog `docs/html5-section-backlog.md` Review column is regenerated from
  the same data; every other column stays untouched.
- The shared profile is read fresh on every write and only requirements with id
  starting `html5.` are modified (notes/applicability/tests); css21/es2020
  entries are preserved byte-for-byte through the round-trip.

Usage:
    python -I scripts/review-section-html5.py --check
    python -I scripts/review-section-html5.py --apply
"""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SECTIONS = ROOT / "Lite.Conformance/Profile/html5-sections.json"
BACKLOG = ROOT / "docs/html5-section-backlog.md"
PROFILE = ROOT / "Lite.Conformance/Profile/lite-html5-css21-es2020-profile.json"
VALID_CLASSIFICATIONS = [
    "unreviewed", "user-agent", "authoring", "informative", "optional", "mixed", "profile-excluded",
]

# ---------------------------------------------------------------------------
# Section review decisions: clause -> (classification, rationale, requirementIds)
# Populated by the H10 batches; a clause absent here stays untouched.
# ---------------------------------------------------------------------------
SECTIONS_REVIEW = {}

# ---------------------------------------------------------------------------
# Profile requirement inventories: id -> {"applicability": ..., "notes": ...,
# "tests": [{"suite", "path", "assertion"?}]}
# ---------------------------------------------------------------------------
REQUIREMENTS = {}

# ---------------------------------------------------------------------------
# Batch 1 — chapter 2 (Common infrastructure), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "2": ("informative",
          "Chapter introduction and shared vocabulary; the normative content is carried by "
          "SS2.1-2.8 and the sections consuming their terms; no independently testable user-agent "
          "requirement is stated at the chapter level.", []),
    "2.1": ("informative",
            "Terminology definitions (content vs IDL attributes, document, HTML/XML document "
            "modes); carried by the sections that consume the terms.", []),
    "2.1.1": ("informative",
              "Defines resource, supported, MIME type, HTML MIME type, critical subresources and "
              "data: URL; the support and fetch obligations live at the consuming sections (SS4.7, "
              "2.6).", []),
    "2.1.2": ("user-agent",
              "Obligations: (1) elements in HTML are placed in the http://www.w3.org/1999/xhtml "
              "namespace for DOM and CSS purposes; (2) elements and attributes defined by this "
              "specification are in the HTML namespace / no namespace unless stated. The "
              "XML-compatible attribute-name rule is a definition consumed by parsing (SS8.2).",
              ["html5.2.1"]),
    "2.1.3": ("informative",
              "DOM tree vocabulary; the DOM dependency is mapped per clause by the plan and the "
              "DOM obligations live at the HTML sections that use it.", []),
    "2.1.4": ("informative",
              "Scripting-flag and processing-model vocabulary; the obligations live at SS4.11 "
              "scripting and 6.1.2 enabling and disabling scripting.", []),
    "2.1.5": ("informative",
              "Defines plugin and plugin content; the processing obligations live at SS4.7.4 "
              "(object), 5.6.7 (plugin load model) and 10.4 (embedded rendering).", []),
    "2.1.6": ("user-agent",
              "Obligations: (1) surrogate-pair treatment rule — where a requirement is defined in "
              "terms of code points, a high+low surrogate pair must be treated as the single code "
              "point and isolated surrogates as the individual code units. The encoding vocabulary "
              "is the Encoding dependency; the encodings parsing uses are carried at SS8.2.2.3.",
              ["html5.2.1"]),
    "2.2": ("informative",
            "RFC2119 conformance terminology and the imperative-algorithm interpretation rule; "
            "boilerplate carried by every normative section.", []),
    "2.2.1": ("informative",
              "Conformance classes (documents vs user agents; interactive, presentation and "
              "visual UA categories); the obligations are distributed across the specification "
              "rather than stated here.", []),
    "2.2.2": ("informative",
              "Dependency list (Unicode, Encoding, XML, URL, Fetch, DOM, Web IDL, UI Events, "
              "COOKIES, ...); the plan maps dependencies per clause and the consuming HTML "
              "sections carry their obligations.", []),
    "2.2.3": ("user-agent",
              "Obligations: (1) user agents must treat elements and attributes they do not "
              "understand as semantically neutral — leaving them in the DOM (for DOM processors) "
              "and styling them according to CSS (for CSS processors). The extension-mechanism "
              "guidance (x-vendor-feature attributes, vendor DOM/event prefixes) is authoring and "
              "implementation guidance, not a testable engine obligation.", ["html5.2.2"]),
    "2.2.4": ("optional",
              "Conditional obligations: they bind only implementations of XPath 1.0 "
              "(document.evaluate) and XSLT 1.0 processors, capabilities outside the published "
              "engine profile (this engine implements neither); no applicable obligation in this "
              "profile today.", []),
    "2.3": ("user-agent",
            "Obligations: (1) the string-comparison vocabulary (exact, ASCII case-insensitive, "
            "compatibility caseless, caseless, byte case-insensitive) is the normative comparison "
            "semantics every implementation obligation references; there is no dedicated test "
            "case because the semantics are exercised by every tokenizer, attribute and DOM "
            "test.", ["html5.2.3"]),
    "2.4": ("informative",
            "Structural introduction to the microsyntaxes; the criteria are defined in the child "
            "sections.", []),
    "2.4.1": ("informative",
              "Parser idiom definitions (space characters, ASCII ranges, collect/skip/strip/split "
              "algorithms); consumed throughout; the obligations live at the consuming "
              "sections.", []),
    "2.4.2": ("author",
              "Boolean-attribute authoring constraint (value must be empty or an ASCII "
              "case-insensitive match for the canonical name); the UA-side rule (presence "
              "represents the true value) is carried by each element's attribute "
              "definition.", []),
    "2.4.3": ("user-agent",
              "Obligations: (1) enumerated-attribute state selection — a specified value matches "
              "a keyword (ASCII case-insensitive, no leading/trailing whitespace) or the "
              "attribute represents the invalid value default, else the missing value default; "
              "(2) an absent attribute falls to the missing value default when one is "
              "defined. Consumed by every enumerated-attribute definition; tested through "
              "per-attribute reflection and behaviour tests.", ["html5.2.4"]),
    "2.4.4": ("author",
              "Numeric validity microsyntaxes (author constraints); the UA-side parse algorithms "
              "are invoked from the consuming attribute definitions, which carry the "
              "obligations.", []),
    "2.4.4.1": ("author",
                "Signed-integer validity and parse rules; consumed at the named attributes "
                "(e.g. ol start via SS4.4.5).", []),
    "2.4.4.2": ("author",
                "Non-negative-integer validity and parse rules; consumed at the named "
                "attributes (e.g. colspan/rowspan via SS4.9.11).", []),
    "2.4.4.3": ("author",
                "Floating-point validity and parse rules; consumed at SS4.10.5 input "
                "min/max/step, SS4.10.14/4.10.15 progress/meter and SS4.11.4 canvas "
                "sizes.", []),
    "2.4.4.4": ("author",
                "Percentage and dimension validity; consumed at the dimension attributes "
                "(SS4.7.16).", []),
    "2.4.4.5": ("author",
                "List-of-integers validity and parse rules; consumed at the named "
                "attributes.", []),
    "2.4.4.6": ("author",
                "List-of-dimensions validity and parse rules; consumed at SS4.7.16 dimension "
                "attributes and the frameset cols/rows reflection (SS11.3.3).", []),
    "2.4.5": ("author",
              "Date/time validity microsyntaxes (author constraints); UA-side consumption is "
              "carried at SS4.5.11 (time datetime), SS4.10.5.1.7-4.10.5.1.8 (input date/time "
              "states) and the media section (SS4.7.10).", []),
    "2.4.5.1": ("author", "Month validity microsyntax; consumed at the input month state "
                "(SS4.10.5.1.x) and time.", []),
    "2.4.5.2": ("author", "Date validity microsyntax; consumed at the input date state and "
                "time.", []),
    "2.4.5.3": ("author", "Yearless-date validity microsyntax; consumed at SS4.5.11 "
                "time.", []),
    "2.4.5.4": ("author", "Time validity microsyntax; consumed at the input time state and "
                "time.", []),
    "2.4.5.5": ("author", "Floating date-and-time validity; consumed at time datetime and "
                "input datetime-local.", []),
    "2.4.5.6": ("author", "Time-zone validity microsyntax.", []),
    "2.4.5.7": ("author", "Global date-and-time validity; consumed where absolute times are "
                "reflected.", []),
    "2.4.5.8": ("author", "Week validity microsyntax; consumed at the input week "
                "state.", []),
    "2.4.5.9": ("author", "Duration validity microsyntax; consumed at media (SS4.7.10) and "
                "time.", []),
    "2.4.5.10": ("author", "Vaguer-moment validity microsyntax.", []),
    "2.4.6": ("author",
              "Simple-colour validity (author constraint); the UA-side parse-simple-colour "
              "algorithm is consumed at the input colour state (SS4.10.5.1.11) and the legacy "
              "colour value parsing at SS10 rendering.", []),
    "2.4.7": ("user-agent",
              "Obligations: (1) the split-a-string-on-spaces algorithm (the DOMTokenList base "
              "operation per the DOM dependency and the operation HTML consumers name); "
              "token-set validity is authoring.", ["html5.2.4"]),
    "2.4.8": ("user-agent",
              "Obligations: (1) the split-a-string-on-commas algorithm (whitespace-stripped "
              "tokens, empty tokens allowed); consumed at the HTML consumers that name it (e.g. "
              "the accept attribute's file filter).", ["html5.2.4"]),
    "2.4.9": ("user-agent",
              "Obligations: (1) the hash-name reference parse rules — content after the first "
              "#, matched against the first element of the given type whose id matches "
              "case-sensitively or whose name matches compatibility-caseless; consumed by the "
              "image-map processing model (SS4.7.13.2).", ["html5.2.4"]),
    "2.4.10": ("author",
               "Media-query validity for the media content attributes (author constraint); the "
               "UA-side evaluation is carried at the consuming sections (SS4.2.4 link, 4.2.6 "
               "style, 4.7.8 source).", []),
    "2.5": ("informative",
            "Structural introduction to the URL obligations; the algorithms are in "
            "SS2.5.1-2.5.3.", []),
    "2.5.1": ("user-agent",
              "Obligations: (1) fallback base URL algorithm (srcdoc documents use the container "
              "document's base; about:blank documents with a creator use the creator's; otherwise "
              "the document's address); (2) document base URL algorithm (frozen base URL of the "
              "first base element with an href in tree order, else the fallback); (3) the "
              "reserved about: URLs this specification defines (about:srcdoc, "
              "about:legacy-compat).", ["html5.2.5"]),
    "2.5.2": ("user-agent",
              "Obligations: (1) resolve-a-URL algorithm — encoding selection (explicit, script "
              "API encoding, or the node's document character encoding), UTF-16 encodings "
              "normalised to UTF-8, URL parser then serializer, failure means unresolvable; "
              "(2) element base URL per XML Base acting as if all Document objects were XML "
              "documents (xml:base honoured).", ["html5.2.5"]),
    "2.5.3": ("user-agent",
              "Obligations: (1) base URL change steps — when xml:base or the document base URL "
              "changes, hyperlink href values and q/blockquote/ins/del cite values that affect "
              "the display are re-resolved; img display is deliberately not affected.",
              ["html5.2.5"]),
    "2.6": ("informative",
            "Structural introduction to fetching; the processing model is SS2.6.1-2.6.7.", []),
    "2.6.1": ("informative",
              "Protocol-equivalence terminology (GET method, response codes, headers); the "
              "HTTP/TLS protocol internals are the published network-stack profile boundary "
              "(html5.profile.network-stack).", []),
    "2.6.2": ("mixed",
              "Obligations (HTML-level fetch processing model; HTTP protocol internals stay "
              "outside per html5.profile.network-stack): (1) referrer determination — override "
              "referrer source, else the active/element document walking out of srcdoc "
              "documents, and no Referer from opaque-origin documents; (2) Referer omitted for "
              "empty/data:/about:blank referrers and fragments stripped; (3) asynchronous unless "
              "the synchronous flag is set, aborting when the task document has no browsing "
              "context; (4) unsupported or non-fetchable schemes act as HTTP 204 No Content with "
              "no other metadata; (5) about:blank fetches return the empty string immediately "
              "with no metadata; (6) redirect handling — force-same-origin mismatches abort as "
              "if the host could not be contacted; (7) the post-fetch cookie update step honours "
              "the block cookies flag.", ["html5.2.6"]),
    "2.6.3": ("profile-excluded",
              "TLS/certificate handling and user-facing certificate warnings sit at the "
              "published network-stack and browser-chrome boundaries (html5.profile.network-"
              "stack); the section adds no engine-visible obligation beyond SS2.6.2's "
              "processing model (https is treated wherever HTTP is referenced).",
              ["html5.profile.network-stack"]),
    "2.6.4": ("user-agent",
              "Obligations: (1) Content-Type metadata must be obtained and interpreted "
              "consistently with the MIME Sniffing specification; (2) the sniffed type (including "
              "the image rules and the text/binary distinction) must be found per that "
              "specification — mapped as the mimesniff dependency per clause.",
              ["html5.2.6"]),
    "2.6.5": ("user-agent",
              "Obligations: (1) the extract-a-character-encoding-from-a-meta-element algorithm — "
              "charset keyword search, space skipping, equals sign, quoted values up to the "
              "earliest matching quote, unquoted values up to space/;/end, getting an encoding "
              "from the substring.", ["html5.2.6"]),
    "2.6.6": ("user-agent",
              "Obligations: (1) CORS settings attribute state table — anonymous and "
              "use-credentials keywords, empty string is Anonymous, invalid value default "
              "Anonymous, missing value default No CORS; (2) canonical case for reflection is "
              "anonymous.", ["html5.2.6"]),
    "2.6.7": ("user-agent",
              "Obligations: (1) potentially CORS-enabled fetch — same-origin, data: and "
              "about:blank short-circuits, No-CORS mode with the taint/fail default origin "
              "behaviour, CORS-same-origin/CORS-cross-origin labelling and the failure modes of "
              "the Fetch dependency's CORS algorithm.", ["html5.2.6"]),
    "2.7": ("informative",
            "Structural introduction to the common DOM interfaces; the obligations are "
            "SS2.7.1-2.7.7.", []),
    "2.7.1": ("user-agent",
              "Obligations: (1) reflection rules for IDL attributes — enumerated attributes "
              "reflect the canonical keyword of the selected state (empty string when no state), "
              "URL attributes reflect the absolute URL on get and parse on set, boolean "
              "attributes reflect presence, unsigned/limited-to-non-negative integers with the "
              "specified clamping and exception behaviours, and DOMTokenList/DOMSettableTokenList "
              "backing attributes. The per-attribute inventories live at the element "
              "sections.", ["html5.2.7"]),
    "2.7.2": ("user-agent",
              "Obligations: (1) HTMLCollection semantics — live collections with length, "
              "item()/namedItem(), supported property names in document order and legacy "
              "platform-object own-property behaviour; (2) HTMLFormControlsCollection namedItem "
              "returns the RadioNodeList for radio groups; (3) HTMLOptionsCollection semantics "
              "for select.options (length mutation, item, add, selectedIndex).",
              ["html5.2.7"]),
    "2.7.2.1": ("user-agent",
                "Obligations: (1) HTMLAllCollection legacy platform-object behaviour — callable "
                "with [[IsHTMLDDA]] truthiness (document.all is undefined-like), named getters, "
                "item/namedItem and the collection's supported property names.",
                ["html5.2.7"]),
    "2.7.2.2": ("user-agent",
                "Obligations: (1) HTMLFormControlsCollection — namedItem on radio groups "
                "returns a live RadioNodeList of the group's controls whose value getter/setter "
                "reads/writes the checked radio.", ["html5.2.7"]),
    "2.7.2.3": ("user-agent",
                "Obligations: (1) HTMLOptionsCollection — live option list for select.options "
                "with length/item/namedItem/add/remove and the selectedIndex "
                "setters.", ["html5.2.7"]),
    "2.7.3": ("user-agent",
              "Obligations: (1) DOMStringMap — the data-* attribute mapping with supported "
              "property names derived per the conversion rules (bare data- attribute and "
              "trailing-hyphen forms excluded from enumeration but readable).",
              ["html5.2.7"]),
    "2.7.4": ("user-agent",
              "Obligations: (1) the transferable-object list and the transfer semantics "
              "(ArrayBuffer and platform objects with a transfer step; transferred objects are "
              "neutered at the source and reconstituted at the target). The API surfaces that "
              "invoke transfers (postMessage, workers) are mapped per clause — Web Messaging is "
              "the published dependency exclusion and workers the scope exclusion.",
              ["html5.2.7"]),
    "2.7.5": ("user-agent",
              "Obligations: (1) the structured clone algorithm — typed values with identity "
              "(Date, RegExp, Map, Set, ArrayBuffer and views, Error types), index back-"
              "references for cycles, materialisation in the target realm, and DataCloneError "
              "for uncloneable values (functions, symbols, DOM wrappers).",
              ["html5.2.7"]),
    "2.7.6": ("informative",
              "Callback vocabulary (callbacks are invoked with the this value the specification "
              "that defines them states); the per-callback this obligations live at the "
              "defining sections.", []),
    "2.7.7": ("user-agent",
              "Obligations: (1) a user agent must not garbage-collect a Document while it is "
              "active or while the user agent has reasons to keep it (registered event "
              "listeners, timers, and the other named cases). Non-deterministic by nature; "
              "evidence is the named static/manual reason rather than a test case.",
              ["html5.2.7"]),
    "2.8": ("user-agent",
            "Obligations: (1) the namespace strings this specification defines (HTML, MathML, "
            "SVG, XLink, XML, XMLNS) are exact; (2) in the HTML syntax namespace prefixes and "
            "declarations have no XML effect and a colon has no special meaning in HTML element "
            "names.", ["html5.2.8"]),
})

REQUIREMENTS.update({
    "html5.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch). Section 2 is shared vocabulary; it states "
                 "no independently testable obligation. Decomposed to html5.2.1-2.8, whose "
                 "inventories and test mappings carry this requirement; recorded as the mapped "
                 "justification for its empty test list.",
    },
    "html5.2.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch, SS2.1-2.1.6). Obligations: (1) elements in "
                 "HTML are placed in the http://www.w3.org/1999/xhtml namespace for DOM and CSS "
                 "purposes (2.1.2) — mapped: parse corpus html/syntax/parsing/resources/tests1.dat "
                 "(every tree-construction case asserts HTML-namespace element creation through "
                 "the engine projection) and dom/nodes/Document-createElement.html; (2) elements "
                 "and attributes defined by the spec are in the HTML namespace/no namespace "
                 "unless stated (2.1.2) — mapped: same corpus; (3) surrogate-pair treatment rule "
                 "(2.1.6) — mapped: html/infrastructure/urls/resolving-urls/query-encoding/lone-"
                 "surrogates.sub.html (isolated surrogates in URL query encoding) and the "
                 "tokenizer corpus (cases are cited by file in these notes rather than the tests "
                 "array, because the profile test schema has no corpus suite; the corpus gates "
                 "at the html5-parse/html5-tokenizer suites measure it). Status stays "
                 "untested.",
    },
    "html5.2.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch, SS2.2-2.2.4). Obligations: (1) user agents "
                 "must treat elements and attributes they do not understand as semantically "
                 "neutral, leaving them in the DOM and styling them according to CSS (2.2.3) — "
                 "mapped: html/infrastructure/conformance-requirements/extensibility/foreign.html; "
                 "(2) conformance-class and dependency vocabulary (2.2.1/2.2.2) — structural; "
                 "(3) XPath 1.0/XSLT 1.0 interaction rules (2.2.4) bind only implementations "
                 "exposing those capabilities — recorded as optional scope with named reason "
                 "'capability outside the published engine profile; no applicable obligation "
                 "today'. Status stays untested.",
    },
    "html5.2.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch). Obligation: (1) the string-comparison "
                 "vocabulary (exact, ASCII case-insensitive, compatibility caseless, caseless, "
                 "byte case-insensitive) is the comparison semantics every other obligation "
                 "references (2.3). Mapped cross-cutting test: html/infrastructure/fetching-"
                 "resources/crossorigin-enumerated-ascii-case-insensitive.html (enumerated "
                 "attribute value comparison); the rest of the semantics have no dedicated case "
                 "— named reason 'cross-cutting semantics exercised by every tokenizer/DOM/"
                 "reflection test; no standalone case exists'. Status stays untested.",
        "tests": [
            {"suite": "wpt",
             "path": "html/infrastructure/fetching-resources/crossorigin-enumerated-ascii-case-insensitive.html",
             "assertion": "Enumerated attribute values are compared ASCII case-insensitively"},
        ],
    },
    "html5.2.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch, SS2.4-2.4.10). Obligations: (1) "
                 "enumerated-attribute state selection — keyword match (ASCII case-insensitive, "
                 "no surrounding whitespace) else invalid value default else missing value "
                 "default; absent attribute falls to the missing value default (2.4.3) — mapped: "
                 "html/infrastructure/fetching-resources/crossorigin-enumerated-ascii-case-"
                 "insensitive.html; (2) split-a-string-on-spaces algorithm (2.4.7) — mapped: "
                 "dom/lists/DOMTokenList-value.html and dom/nodes/getElementsByClassName-"
                 "whitespace-class-names.html (through the DOM dependency's token lists); "
                 "(3) split-a-string-on-commas algorithm (2.4.8) — mapped: no dedicated vendored "
                 "case; named reason 'no vendored coverage; obligation recorded'; (4) hash-name "
                 "reference parse rules (2.4.9) — mapped: html/semantics/embedded-content/image-"
                 "maps/image-map-processing-model/hash-name-reference.html; (5) the numeric/"
                 "date/colour microsyntaxes (2.4.4-2.4.6, 2.4.10) are authoring validity rules "
                 "whose UA-side algorithms are invoked at the consuming attribute sections — "
                 "mapped there (input states, dimension attributes, image maps). Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt",
             "path": "html/infrastructure/fetching-resources/crossorigin-enumerated-ascii-case-insensitive.html",
             "assertion": "Enumerated attribute state selection with ASCII case-insensitive keywords"},
            {"suite": "wpt", "path": "dom/lists/DOMTokenList-value.html",
             "assertion": "Space-separated token parsing (split on spaces) via DOMTokenList"},
            {"suite": "wpt", "path": "dom/nodes/getElementsByClassName-whitespace-class-names.html",
             "assertion": "Class token sets split on space characters"},
            {"suite": "wpt",
             "path": "html/semantics/embedded-content/image-maps/image-map-processing-model/hash-name-reference.html",
             "assertion": "Hash-name reference resolves by id (case-sensitive) or name (compatibility caseless)"},
        ],
    },
    "html5.2.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch, SS2.5-2.5.3). Obligations: (1) fallback "
                 "base URL (srcdoc inherits the container's; about:blank with a creator inherits "
                 "the creator's; otherwise the document address) and document base URL (frozen "
                 "base URL of the first base element with href in tree order) (2.5.1) — mapped: "
                 "html/infrastructure/urls/base-url/document-base-url-changes-about-srcdoc-2."
                 "https.html and html/infrastructure/urls/terminology-0/multiple-base.sub.html; "
                 "(2) resolve-a-URL with document/script encoding selection and UTF-16 to UTF-8 "
                 "normalisation (2.5.2) — mapped: html/infrastructure/urls/resolving-urls/"
                 "query-encoding/attributes.sub.html; (3) element base URL honours xml:base "
                 "acting as if all Documents were XML documents (2.5.2) — mapped: "
                 "html/infrastructure/urls/dynamic-changes-to-base-urls/dynamic-urls.sub.html "
                 "(xml:base changes re-resolve attributes); (4) base URL change steps re-resolve "
                 "hyperlink href and q/blockquote/ins/del cite, not img display (2.5.3) — mapped: "
                 "html/infrastructure/urls/dynamic-changes-to-base-urls/dynamic-urls.sub.html. "
                 "Status stays untested.",
        "tests": [
            {"suite": "wpt",
             "path": "html/infrastructure/urls/base-url/document-base-url-changes-about-srcdoc-2.https.html",
             "assertion": "srcdoc documents inherit the container document's base URL"},
            {"suite": "wpt", "path": "html/infrastructure/urls/terminology-0/multiple-base.sub.html",
             "assertion": "First base element with href wins; subsequent base elements ignored"},
            {"suite": "wpt", "path": "html/infrastructure/urls/resolving-urls/query-encoding/attributes.sub.html",
             "assertion": "URL resolution uses the document character encoding for query escaping"},
            {"suite": "wpt", "path": "html/infrastructure/urls/dynamic-changes-to-base-urls/dynamic-urls.sub.html",
             "assertion": "Base URL changes re-resolve affected attributes"},
        ],
    },
    "html5.2.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch, SS2.6-2.6.7). Obligations (HTML-level "
                 "fetch processing; HTTP protocol internals excluded per html5.profile.network-"
                 "stack): (1) referrer determination including srcdoc walk-out and opaque-origin "
                 "omission (2.6.2) — mapped: no dedicated vendored case; named reason 'network-"
                 "side behaviour; recorded for the Milestone 4/6 evidence runs'; (2) unsupported "
                 "schemes act as HTTP 204 with no metadata and about:blank fetches return the "
                 "empty string immediately (2.6.2) — mapped: no dedicated vendored case; named "
                 "reason 'network-side behaviour recorded for the Milestone 4/6 evidence runs'; "
                 "(3) Content-Type and sniffed type "
                 "per MIME Sniffing (2.6.4) — mapped: mimesniff/mime-types/parsing.any.js; "
                 "(4) extract-a-character-encoding-from-a-meta-element algorithm (2.6.5) — "
                 "mapped: unit Lite.Tests/EncodingSnifferTests.cs#MetaHttpEquivalent_PrescanExtractsCharsetFromContent "
                 "and #MetaPrescan_DecodesWhenTransportIsSilent (the prescan applies this algorithm "
                 "to meta content); (5) CORS settings attribute state table and "
                 "reflection canonical case (2.6.6) — mapped: html/infrastructure/fetching-"
                 "resources/crossorigin-enumerated-ascii-case-insensitive.html; (6) potentially "
                 "CORS-enabled fetch modes and labelling (2.6.7) — mapped: the fetch/cors "
                 "dependency root (mapped per clause, dependency-mapped per the plan). Status "
                 "stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/EncodingSnifferTests.cs#MetaHttpEquivalent_PrescanExtractsCharsetFromContent",
             "assertion": "The meta-charset extraction algorithm drives the encoding prescan"},
            {"suite": "wpt", "path": "mimesniff/mime-types/parsing.any.js",
             "assertion": "Content-Type metadata parsing per MIME Sniffing"},
            {"suite": "wpt",
             "path": "html/infrastructure/fetching-resources/crossorigin-enumerated-ascii-case-insensitive.html",
             "assertion": "CORS settings attribute states and reflection"},
        ],
    },
    "html5.2.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch, SS2.7-2.7.7). Obligations: (1) reflection "
                 "rules for IDL attributes (2.7.1) — carried at the element sections' per-"
                 "attribute inventories, mapped by their tests (e.g. unit Lite.Tests/"
                 "ObsoleteTests.cs reflection matrix); (2) HTMLCollection legacy platform-object "
                 "semantics — own property names exactly the indices then supported names, "
                 "resisting strict delete/define, 2^32-1 boundary, expandos shadowing named "
                 "properties, foreign-receiver throws (2.7.2) — mapped: unit Lite.Tests/"
                 "DomAuthorityTests.cs and wpt html/infrastructure/common-dom-interfaces/"
                 "collections/htmlallcollection.html + dom/collections/*; (3) "
                 "HTMLFormControlsCollection radio groups (2.7.2.2) — mapped: html/infrastructure/"
                 "common-dom-interfaces/collections/radionodelist.html; (4) "
                 "HTMLOptionsCollection (2.7.2.3) — mapped: html/infrastructure/common-dom-"
                 "interfaces/collections/htmloptionscollection.html; (5) DOMStringMap supported "
                 "property names (2.7.3) — mapped: dom/collections/domstringmap-supported-"
                 "property-names.html and unit Lite.Tests/DomAuthorityTests.cs#DOMStringMap_OwnNamesCoverEmptyAndHyphenForms; (6) transferable "
                 "objects and the structured clone algorithm (2.7.4/2.7.5) — mapped: html/"
                 "infrastructure/safe-passing-of-structured-data/structuredclone_0.html and "
                 "window-postmessage.window.js plus unit Lite.Tests/MessagingTests.cs#StructuredClone_TypedValuesAndCyclesSurvive and #StructuredClone_NonClonablesRaiseDataCloneError; (7) "
                 "garbage-collection retention rules (2.7.7) — non-deterministic; named reason "
                 "'static/manual evidence at Milestone 6'. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/DomAuthorityTests.cs#HTMLCollection_OwnPropertyNamesAreIndicesThenSupportedNames",
             "assertion": "Legacy platform-object own-property semantics of HTMLCollection"},
            {"suite": "unit", "path": "Lite.Tests/DomAuthorityTests.cs#DOMStringMap_OwnNamesCoverEmptyAndHyphenForms",
             "assertion": "DOMStringMap supported property name enumeration"},
            {"suite": "unit", "path": "Lite.Tests/DomAuthorityTests.cs#DOMTokenList_CoverageGatesByInterfaceAndNamespace",
             "assertion": "DOMTokenList coverage gated by interface and namespace"},
            {"suite": "wpt", "path": "html/infrastructure/common-dom-interfaces/collections/htmlallcollection.html",
             "assertion": "HTMLAllCollection named properties and callable undefined-ness"},
            {"suite": "wpt", "path": "html/infrastructure/common-dom-interfaces/collections/radionodelist.html",
             "assertion": "HTMLFormControlsCollection namedItem returns the radio group's RadioNodeList"},
            {"suite": "wpt", "path": "html/infrastructure/common-dom-interfaces/collections/htmloptionscollection.html",
             "assertion": "HTMLOptionsCollection semantics on select.options"},
            {"suite": "wpt", "path": "dom/collections/domstringmap-supported-property-names.html",
             "assertion": "DOMStringMap supported property name enumeration"},
            {"suite": "wpt", "path": "html/infrastructure/safe-passing-of-structured-data/structuredclone_0.html",
             "assertion": "Structured clone algorithm over typed values"},
            {"suite": "unit", "path": "Lite.Tests/MessagingTests.cs#StructuredClone_TypedValuesAndCyclesSurvive",
             "assertion": "Structured clone serialises typed values with identity"},
            {"suite": "unit", "path": "Lite.Tests/MessagingTests.cs#StructuredClone_NonClonablesRaiseDataCloneError",
             "assertion": "Uncloneable values raise DataCloneError"},
        ],
    },
    "html5.2.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS2 batch). Obligations: (1) the exact namespace "
                 "strings (HTML, MathML, SVG, XLink, XML, XMLNS) (2.8) — mapped: parse corpus "
                 "html/syntax/parsing/resources/tests1.dat (HTML/MathML/SVG namespaces through "
                 "the tree construction) and dom/nodes/Document-createElementNS.html; (2) in the "
                 "HTML syntax a colon has no special meaning in element names (2.8) — mapped: no "
                 "dedicated vendored case; named reason 'exercised by tree-construction cases "
                 "with colon tag names; cite the parse corpus root html/syntax/parsing/"
                 "resources/ and the tokenizer corpus at Milestone 6 evidence'. Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/syntax/parsing/resources/tests1.dat",
             "assertion": "Tree construction creates HTML-namespace elements"},
            {"suite": "wpt", "path": "dom/nodes/Document-createElementNS.html",
             "assertion": "Namespace strings resolve per SS2.8"},
        ],
    },
})

# Review-column vocabulary for the backlog (H10 protocol).
OBLIGATION_PREFIXES = ("Obligations:", "Reviewed")


# ---------------------------------------------------------------------------
# Batch 2 — chapter 3 (Semantics, structure, and APIs of HTML documents),
# reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "3": ("informative",
          "Chapter introduction; the normative content is SS3.1-3.2.", []),
    "3.1": ("informative",
            "Structural introduction to Documents; the obligations are SS3.1.1-3.1.3.", []),
    "3.1.1": ("user-agent",
              "Obligations: (1) the Document interface members this specification extends the "
              "DOM with (resource metadata management, DOM tree accessors, dynamic markup "
              "insertion, user interaction members, onreadystatechange) — the per-member "
              "obligations are carried at the sections that define them (SS3.1.2, 3.1.3, 6.3, "
              "7.4); (2) the overridden reload algorithm — document.open()/write() set the "
              "reload override flag and buffer, and performing an overridden reload navigates "
              "from the buffer with replacement enabled, reusing the address as the override "
              "URL.", ["html5.3.1"]),
    "3.1.2": ("user-agent",
              "Obligations: (1) referrer attribute returns the document's referrer (empty when "
              "blocked or absent); (2) cookie attribute — cookie-averse Documents (no browsing "
              "context, or address without a server-based naming authority) return the empty "
              "string and ignore sets; non scheme/host/port origins throw SecurityError; "
              "otherwise the RFC 6265 non-HTTP cookie-string read/write applies; (3) lastModified "
              "returns the source file's last modification in MM/DD/YYYY hh:mm:ss local-time "
              "form, or the current time when unknown; (4) readyState returns loading/interactive/"
              "complete per the load pipeline; (5) title and dir management per SS4.2.2/4.2.5 "
              "is carried there.", ["html5.3.1"]),
    "3.1.3": ("user-agent",
              "Obligations: (1) the html element of a document (root element when an html "
              "element); (2) head getter — the first head element child of the html element, "
              "else null; (3) title getter/setter algorithms (SVG documents defer to the SVG "
              "interface when supported; getter concatenates the title element's child Text "
              "data and strips/collapses whitespace; setter creates the title element in head "
              "when missing, replaces children with one Text node, and does nothing with no "
              "head element); (4) body getter/setter — first body or frameset child of html, "
              "setter throws HierarchyRequestError for other elements and replaces otherwise; "
              "(5) the images/embeds/plugins/links/forms/scripts live collections; (6) "
              "getElementsByName (document order, name attribute, case-sensitivity rules); "
              "(7) getElementsByClassName with the DOM specification's class matching.",
              ["html5.3.1"]),
    "3.2": ("informative",
            "Structural introduction to elements; the obligations are SS3.2.1-3.2.7.", []),
    "3.2.1": ("author",
              "Elements have intrinsic meaning (semantics); authoring guidance about not "
              "representing things with the wrong element; no user-agent obligation beyond the "
              "per-element definitions.", []),
    "3.2.2": ("user-agent",
              "Obligations: (1) HTML elements implement and expose to scripts the interfaces "
              "listed for them (including HTML elements in XML documents); (2) HTMLElement is "
              "the base interface with its listed members (title/lang/translate/dir/dataset/"
              "hidden/click/tabIndex/focus/blur/accessKey/accessKeyLabel/contentEditable/"
              "isContentEditable/spellcheck plus GlobalEventHandlers); (3) HTMLUnknownElement "
              "is the interface for HTML elements this specification does not define.",
              ["html5.3.2"]),
    "3.2.3": ("informative",
              "Element-definition boilerplate (how the sections describe content model, DOM "
              "interface, rendering and author constraints); carries no independent "
              "obligation.", []),
    "3.2.3.1": ("informative",
                "Attribute-definition boilerplate; carries no independent obligation.", []),
    "3.2.4": ("author", "Content-model authoring rules (what children each element permits); "
              "checked by validators, not by user agents.", []),
    "3.2.4.1": ("author", "Kinds-of-content classification boilerplate; carried by the "
                "per-element content models.", []),
    "3.2.4.1.1": ("author", "Metadata content definition.", []),
    "3.2.4.1.2": ("author", "Flow content definition.", []),
    "3.2.4.1.3": ("author", "Sectioning content definition.", []),
    "3.2.4.1.4": ("author", "Heading content definition.", []),
    "3.2.4.1.5": ("author", "Phrasing content definition.", []),
    "3.2.4.1.6": ("author", "Embedded content definition.", []),
    "3.2.4.1.7": ("author", "Interactive content definition.", []),
    "3.2.4.1.8": ("author", "Palpable content definition.", []),
    "3.2.4.1.9": ("author", "Script-supporting elements definition.", []),
    "3.2.4.2": ("author", "Transparent content-model authoring rule.", []),
    "3.2.4.3": ("author", "Paragraph definition used by authoring rules (blockquote/figure "
                "citations, p element semantics).", []),
    "3.2.5": ("user-agent",
              "Obligations: (1) the global attribute list applies to all HTML elements (even "
              "those this specification does not define); (2) elements from other namespaces "
              "with same-named attributes are not elements with these attributes — the "
              "attribute semantics apply to HTML elements only (the directionality example "
              "defines the rule).", ["html5.3.2"]),
    "3.2.5.1": ("user-agent",
                "Obligations: (1) the id attribute's value must not contain space characters "
                "and must be unique among the tree's ids (authoring), and (2) the identifier "
                "is what getElementById and fragment navigation resolve (user-agent).",
                ["html5.3.2"]),
    "3.2.5.2": ("mixed",
                "Obligations: (1) the title attribute's value contributes the element's "
                "advisory information (exposed as the tooltip per the rendering section — UI "
                "chrome, not engine-visible); (2) HTMLElement.title reflects the attribute "
                "(carried at the reflection inventory SS2.7.1). Author constraints: newlines "
                "in titles.", ["html5.3.2"]),
    "3.2.5.3": ("user-agent",
                "Obligations: (1) lang/xml:lang determine the element's language for CSS "
                ":lang matching, platform behaviors (speech, spellcheck) and consumer "
                "behaviours; (2) xml:lang takes priority in XML documents; (3) HTMLElement.lang "
                "reflects the attribute. The :lang matching rules are the CSS dependency's.",
                ["html5.3.2"]),
    "3.2.5.4": ("user-agent",
                "Obligations: (1) the translate attribute selects the element's translation "
                "mode (yes/no/inherit per the enumeration rules) and (2) HTMLElement.translate "
                "reflects it; (3) the mode is exposed to translation tools (platform behaviour; "
                "no engine-visible test).", ["html5.3.2"]),
    "3.2.5.5": ("mixed",
                "Authoring: xml:base is not allowed in HTML documents; user-agent: honored as "
                "the element's base URL per SS2.5.2 (mapped there).", ["html5.3.2", "html5.2.5"]),
    "3.2.5.6": ("user-agent",
                "Obligations: (1) the dir attribute state table (ltr/rtl/auto with the "
                "auto-state directionality algorithm on text/input/textarea); (2) the "
                "element's directionality feeds CSS 'direction'/'unicode-bidi' via the UA "
                "stylesheet rules the rendering section mandates (SS3.2.6.2) and the dirname "
                "submission field; (3) HTMLElement.dir reflects the canonical keyword.",
                ["html5.3.2"]),
    "3.2.5.7": ("author",
                "Class attribute authoring constraints; token matching is the DOM "
                "specification's (getElementsByClassName and DOMTokenList obligations are the "
                "DOM dependency's, exercised at SS2.4.7/2.7.x mappings).", []),
    "3.2.5.8": ("mixed",
                "Authoring: the style attribute value must match the CSS syntax; user-agent: "
                "the value is parsed as a declaration list per the CSSOM/CSS 2.1 dependency "
                "and applies to the element — mapped by the css21 track's cascade "
                "obligations (css21.13.2.1-style-attribute).", ["html5.3.2"]),
    "3.2.5.9": ("user-agent",
                "Obligations: (1) any attribute whose name starts with data- followed by at "
                "least one character not in A-Z is a valid custom data attribute (authoring); "
                "(2) the dataset DOMStringMap exposes them with the name conversion rules "
                "((3) supported property names per SS2.7.3).", ["html5.3.2"]),
    "3.2.6": ("informative",
              "Structural introduction to the bidirectional-algorithm requirements.",
              []),
    "3.2.6.1": ("author",
                "Authoring conformance criteria for bidi-algorithm formatting characters "
                "(unpaired RLE/RLO/LRE/LRO/RLI/LRI/FSI/PDF/PDI in text content must be "
                "accompanied by U+202D/U+202C or escaped as entities); validator "
                "material.", []),
    "3.2.6.2": ("user-agent",
                "Obligations: (1) user agents must implement the Unicode bidirectional "
                "algorithm for ordering; (2) HTML maps to the UBA through CSS "
                "'unicode-bidi'/'direction'/'content' with the rendering section's UA "
                "stylesheet rules (or an equivalent styling language), and the listed "
                "elements/attributes (dir, bdi, bdo, br, pre, textarea, wbr) are requirements "
                "on all user agents regardless of the suggested default rendering.",
                ["html5.3.2"]),
    "3.2.7": ("profile-excluded",
              "The WAI-ARIA section's user-agent obligations are the accessibility platform "
              "mappings (html5.profile.accessibility-platform); the role/state/property "
              "authoring tables are conformance-checker material.", ["html5.profile.accessibility-platform"]),
    "3.2.7.1": ("profile-excluded",
                "ARIA role attribute authoring table; user-agent side is the excluded "
                "accessibility platform mapping.", ["html5.profile.accessibility-platform"]),
    "3.2.7.2": ("profile-excluded",
                "ARIA state/property authoring table; user-agent side is the excluded "
                "accessibility platform mapping.", ["html5.profile.accessibility-platform"]),
    "3.2.7.3": ("profile-excluded",
                "Strong native semantics (implicit ARIA semantics for HTML elements); the "
                "mapping obligation is the excluded accessibility platform mapping.",
                ["html5.profile.accessibility-platform"]),
    "3.2.7.4": ("profile-excluded",
                "Implicit ARIA semantics table; user-agent side is the excluded accessibility "
                "platform mapping.", ["html5.profile.accessibility-platform"]),
    "3.2.7.5": ("profile-excluded",
                "Allowed ARIA roles/states/properties authoring table; user-agent side is the "
                "excluded accessibility platform mapping.", ["html5.profile.accessibility-platform"]),
})

REQUIREMENTS.update({
    "html5.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS3 batch). Chapter introduction; no independently "
                 "testable obligation. Decomposed to html5.3.1-3.2; recorded as the mapped "
                 "justification for its empty test list.",
    },
    "html5.3.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS3 batch, SS3.1-3.1.3). Obligations: (1) Document "
                 "interface extension members (3.1.1) — carried at the defining sections and "
                 "mapped there (SS3.1.2, 3.1.3, 6.3, 7.4); (2) the overridden reload algorithm "
                 "(3.1.1) — mapped: the frame-level document.open/write/close stream the "
                 "dynamic-markup package measures — unit Lite.Tests/DocumentWriteTests.cs "
                 "(frame open/close cases) and wpt html/browsers/browsing-the-web/navigating-"
                 "across-documents/document-write/ (the dynamic-markup cluster); (3) referrer "
                 "attribute (3.1.2) — mapped: html/dom/documents/resource-metadata-management/ "
                 "has no referrer case; named reason 'network-side value; Milestone 4 origins/"
                 "navigation package records it'; (4) cookie attribute semantics incl. "
                 "cookie-averse Documents and SecurityError (3.1.2) — mapped: unit Lite.Tests/"
                 "CookieTests.cs and wpt html/dom/documents/resource-metadata-management/"
                 "document-cookie.html; (5) lastModified format (3.1.2) — mapped: wpt html/dom/"
                 "documents/resource-metadata-management/document-lastModified.html; (6) "
                 "readyState (3.1.2) — mapped: html/dom/documents/resource-metadata-management/"
                 "document-readyState.html; (7) title getter/setter (3.1.3) — mapped: html/dom/"
                 "documents/dom-tree-accessors/document.title-01.html and unit Lite.Tests/"
                 "DomAuthorityTests.cs#Title_FollowsEngineTreeMutations; (8) body getter/setter "
                 "(3.1.3) — mapped: html/dom/documents/dom-tree-accessors/Document.body.html; "
                 "(9) head getter (3.1.3) — mapped: html/dom/documents/dom-tree-accessors/"
                 "document.head-01.html; (10) images/embeds/plugins/links/forms/scripts "
                 "collections (3.1.3) — mapped: document.images.html, document.links.html, "
                 "document.forms.html, document.scripts.html, document.embeds-document.plugins-"
                 "01.html; (11) getElementsByName (3.1.3) — mapped: html/dom/documents/dom-tree-"
                 "accessors/document.getElementsByName/document.getElementsByName-case.html; "
                 "(12) getElementsByClassName (3.1.3) — mapped: html/dom/documents/dom-tree-"
                 "accessors/document.getElementsByClassName-same.html. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/CookieTests.cs#Cookie_RoundTripAndJoin",
             "assertion": "document.cookie reads/writes the session cookie jar per RFC 6265"},
            {"suite": "wpt", "path": "html/dom/documents/resource-metadata-management/document-cookie.html",
             "assertion": "cookie attribute get/set semantics"},
            {"suite": "wpt", "path": "html/dom/documents/resource-metadata-management/document-readyState.html",
             "assertion": "readyState enumerates loading/interactive/complete"},
            {"suite": "wpt", "path": "html/dom/documents/resource-metadata-management/document-lastModified.html",
             "assertion": "lastModified format and fallback"},
            {"suite": "unit", "path": "Lite.Tests/DomAuthorityTests.cs#Title_FollowsEngineTreeMutations",
             "assertion": "title getter reads the projected TITLE element through engine mutations"},
            {"suite": "wpt", "path": "html/dom/documents/dom-tree-accessors/document.title-01.html",
             "assertion": "title getter/setter algorithms"},
            {"suite": "wpt", "path": "html/dom/documents/dom-tree-accessors/Document.body.html",
             "assertion": "body getter/setter incl. HierarchyRequestError"},
            {"suite": "wpt", "path": "html/dom/documents/dom-tree-accessors/document.head-01.html",
             "assertion": "head getter"},
            {"suite": "wpt", "path": "html/dom/documents/dom-tree-accessors/document.images.html",
             "assertion": "images collection is live"},
            {"suite": "wpt", "path": "html/dom/documents/dom-tree-accessors/document.getElementsByName/document.getElementsByName-case.html",
             "assertion": "getElementsByName case-sensitivity rules"},
            {"suite": "wpt", "path": "html/dom/documents/dom-tree-accessors/document.getElementsByClassName-same.html",
             "assertion": "getElementsByClassName class matching"},
        ],
    },
    "html5.3.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS3 batch, SS3.2-3.2.7). Obligations: (1) HTML "
                 "elements expose their listed interfaces incl. in XML documents (3.2.2) — "
                 "mapped: unit Lite.Tests/WebIdlInterfaceTests.cs#InterfaceObjects_ChainAndIdentity; "
                 "(2) HTMLUnknownElement for undefined HTML elements (3.2.2) — mapped: dom/nodes/"
                 "Document-createElement.html (unknown-name elements) — the interface chain is "
                 "asserted through the engine's element interface bootstrap; (3) the global "
                 "attributes apply to HTML elements only and same-named attributes on foreign-"
                 "namespace elements are not these attributes (3.2.5) — mapped: html/dom/"
                 "elements/global-attributes/translate-non-html-translation-mode.html; (4) id "
                 "uniqueness/resolution (3.2.5.1) — mapped: html/dom/elements/global-attributes/"
                 "id-name.html; (5) title advisory information (3.2.5.2) — mapped: html/dom/"
                 "elements/global-attributes/title-manual.html is the manual-evidence row — "
                 "named reason 'tooltip rendering is UI chrome; manual evidence at Milestone 6'; "
                 "reflection mapped at SS2.7.1; (6) language determination via lang/xml:lang "
                 "(3.2.5.3) — mapped: html/dom/elements/global-attributes/the-lang-attribute-"
                 "001.html through -010 and lang-xmllang-01.html; (7) translation mode (3.2.5.4) "
                 "— mapped: html/dom/elements/global-attributes/the-translate-attribute-007.html "
                 "and translate-enumerated-ascii-case-insensitive.html; (8) dir state table and "
                 "directionality (3.2.5.6) — mapped: html/dom/elements/global-attributes/"
                 "dir-shadow-01.html family and dir_auto-*; (9) data-* / dataset (3.2.5.9) — "
                 "mapped: html/dom/elements/global-attributes/dataset.html and the SS2.7.3 "
                 "mappings; (10) style attribute (3.2.5.8) — the CSS 2.1 dependency carries "
                 "the cascade mapping (css21.13.2.1-style-attribute); (11) bidi user-agent "
                 "criteria (3.2.6.2) — mapped: unit Lite.Tests/BidiUbaTests.cs and Lite.Tests/"
                 "BidiBoxModelTests.cs (UBA ordering and the direction/unicode-bidi UA rules); "
                 "rendering obligations carried at SS10.3.5; (12) WAI-ARIA mapping obligations "
                 "(3.2.7.x) are the published accessibility platform exclusion (html5.profile."
                 "accessibility-platform). Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/WebIdlInterfaceTests.cs#InterfaceObjects_ChainAndIdentity",
             "assertion": "Interface chain and identity for element interfaces"},
            {"suite": "wpt", "path": "html/dom/elements/elements-in-the-dom/historical.html",
             "assertion": "Elements-in-the-DOM historical surface"},
            {"suite": "wpt", "path": "html/dom/elements/global-attributes/id-name.html",
             "assertion": "id attribute value rules and resolution"},
            {"suite": "wpt", "path": "html/dom/elements/global-attributes/the-lang-attribute-001.html",
             "assertion": "lang attribute language determination"},
            {"suite": "wpt", "path": "html/dom/elements/global-attributes/lang-xmllang-01.html",
             "assertion": "xml:lang priority"},
            {"suite": "wpt", "path": "html/dom/elements/global-attributes/the-translate-attribute-007.html",
             "assertion": "translate attribute translation-mode inheritance"},
            {"suite": "wpt", "path": "html/dom/elements/global-attributes/translate-enumerated-ascii-case-insensitive.html",
             "assertion": "translate enumerated state selection"},
            {"suite": "wpt", "path": "html/dom/elements/global-attributes/dir-shadow-01.html",
             "assertion": "dir attribute state table and directionality"},
            {"suite": "wpt", "path": "html/dom/elements/global-attributes/dataset.html",
             "assertion": "dataset custom data attribute exposure"},
            {"suite": "unit", "path": "Lite.Tests/BidiUbaTests.cs#Reorder_BaseLtr_ArabicIslandReverses",
             "assertion": "Unicode bidirectional algorithm ordering"},
            {"suite": "unit", "path": "Lite.Tests/BidiBoxModelTests.cs#RtlNormal_KeepsSpanPaddingLeftOnPhysicalLeft",
             "assertion": "Directionality feeds the CSS direction handling in layout"},
        ],
    },
})


# ---------------------------------------------------------------------------
# Batch 3 — chapter 4.10 (Forms), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "4.10": ("informative",
             "Structural introduction to forms; the obligations are SS4.10.1-4.10.23.", []),
    "4.10.1": ("informative",
               "Tutorial introduction (writing a form's user interface, server-side "
               "processing, client-side validation overview); authoring material; SS4.10.1.4 "
               "and 4.10.1.5 preview obligations carried at SS4.10.21/4.10.5.", []),
    "4.10.1.1": ("informative", "Tutorial: writing a form's user interface.", []),
    "4.10.1.2": ("informative", "Tutorial: implementing server-side processing.", []),
    "4.10.1.3": ("informative", "Tutorial: configuring a form to communicate with a server.", []),
    "4.10.1.4": ("informative", "Tutorial: client-side form validation overview; the "
                 "constraint-validation obligations are SS4.10.21.", []),
    "4.10.1.5": ("informative", "Tutorial: date, time and number formats; the localisation "
                 "leeway is a UA guidance note, obligations carried at SS4.10.5.", []),
    "4.10.2": ("author",
               "Form-associated custom element category definitions and the listed control "
               "categories (submittable, labelable, etc.); the categories are definitions "
               "consumed by SS4.10.18/4.10.22/4.10.4 (authoring-facing).", []),
    "4.10.3": ("user-agent",
               "Obligations: (1) the form element's DOM interface (HTMLFormElement: acceptCharset, "
               "action, autocomplete, enctype, encoding, method, name, noValidate, target; "
               "elements getter (HTMLFormControlsCollection), length, submit(), requestSubmit(), "
               "reset(), checkValidity(), reportValidity() and the form-submission behaviour); "
               "(2) autocomplete attribute processing; (3) the name/content attribute reflection "
               "and the [OverrideBuiltins] named/indexed element access; (4) URL-decomposed "
               "action/method/target reflection rules (formAction etc. reflect per the URL "
               "reflection rules).", ["html5.4.10.3"]),
    "4.10.4": ("user-agent",
               "Obligations: (1) labelable element list; (2) the label element's labeled "
               "control algorithm (for attribute hash-reference or first labelable descendant); "
               "(3) activation forwarding — clicking a label runs synthetic click on the "
               "labeled control (unless interactive content inside); (4) focus forwarding to "
               "the control; (5) HTMLLabelElement interface (form, htmlFor reflection, control "
               "getter).", ["html5.4.10.4"]),
    "4.10.5": ("user-agent",
               "Obligations: (1) the input element's per-state value sanitization algorithms; "
               "(2) per-state validity constraints; (3) activation behaviour per state "
               "(checkbox/radio space/click toggling, submit/image/reset/button); (4) the "
               "value/checked IDL semantics including dirty flags; (5) common APIs — "
               "valueAsNumber/valueAsDate, stepUp/stepDown, select/setSelectionRange/"
               "setRangeText for text-like states, files/FileList for file state; (6) cloning "
               "steps; (7) the disabled/readonly/required/multiple/pattern/min/max/step/list/"
               "placeholder/maxlength/minlength/size attributes' behaviour per "
               "SS4.10.5.3/4.10.19; (8) autocomplete; (9) common event behaviours "
               "(input/change events per SS4.10.5.5).", ["html5.4.10.5"]),
    "4.10.5.1": ("author",
                 "State table boilerplate mapping type keywords to the defined states; the "
                 "per-state obligations are the child sections.", []),
    "4.10.5.1.1": ("author", "Hidden state: value sanitization (strip newlines) is a UA rule "
                   "carried by html5.4.10.5's inventory; author constraints trivial.", ["html5.4.10.5"]),
    "4.10.5.1.2": ("author", "Text/Search states; value sanitization (strip newlines) carried "
                   "by html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.3": ("author", "Telephone state; value sanitization carried by html5.4.10.5.",
                   ["html5.4.10.5"]),
    "4.10.5.1.4": ("author", "URL state: value sanitization (strip newlines) and the validity "
                   "rule (absolute URL) carried by html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.5": ("author", "E-mail state: value sanitization, multiple-mode comma-separated "
                   "validity and IDN rules carried by html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.6": ("author", "Password state: sanitization carried by html5.4.10.5.",
                   ["html5.4.10.5"]),
    "4.10.5.1.7": ("author", "Date state: value sanitization (date validity) carried by "
                   "html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.8": ("author", "Month/Week/Time/Local Date-and-Time states: sanitization carried "
                   "by html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.9": ("author", "Number state: floating-point validity and sanitization carried "
                   "by html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.10": ("author", "Range state: sanitization (clamp to max, default 50) carried by "
                    "html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.11": ("author", "Color state: sanitization (lowercase simple colour, default "
                    "#000000) carried by html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.12": ("author", "Checkbox state: value default 'on', checkedness, activation "
                    "carried by html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.13": ("author", "Radio Button state: group checkedness semantics carried by "
                    "html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.14": ("author", "File Upload state: FileList/files/value semantics carried by "
                    "html5.4.10.5.", ["html5.4.10.5"]),
    "4.10.5.1.15": ("author", "Submit Button state: activation and form submission carried by "
                    "html5.4.10.5/4.10.22.", ["html5.4.10.5", "html5.4.10.22"]),
    "4.10.5.1.16": ("author", "Image Button state: activation, coordinate submission carried "
                    "by html5.4.10.5/4.10.22.", ["html5.4.10.5", "html5.4.10.22"]),
    "4.10.5.1.17": ("author", "Reset Button state: activation resets the form owner carried by "
                    "html5.4.10.5/4.10.23.", ["html5.4.10.5", "html5.4.10.23"]),
    "4.10.5.1.18": ("author", "Button state: inert activation carried by html5.4.10.5.",
                    ["html5.4.10.5"]),
    "4.10.5.2": ("informative",
                 "Implementation notes on localisation (guidance, not normative obligations).", []),
    "4.10.5.3": ("informative", "Introduction to the common input attributes; obligations are "
                 "the child sections plus SS4.10.19.", []),
    "4.10.5.3.1": ("user-agent", "Obligations: (1) maxlength/minlength are mutable strings "
                   "limiting value length for text-like states with code-point semantics and "
                   "the tooLong/tooShort constraints; (2) parsing/validation rules per "
                   "SS4.10.19.3/4.10.19.4.", ["html5.4.10.5"]),
    "4.10.5.3.2": ("user-agent", "Obligations: (1) size is a valid non-negative integer "
                   "setting the rendered width hint for text-like states; (2) reflection "
                   "defaults (20) and per-state presence.", ["html5.4.10.5"]),
    "4.10.5.3.3": ("user-agent", "Obligations: (1) readonly applies only to text-like states; "
                   "constraint validation exempt; value setter unaffected; (2) reflection.",
                   ["html5.4.10.5"]),
    "4.10.5.3.4": ("user-agent", "Obligations: (1) required applies to the specified states; "
                   "(2) valueMissing constraint per state (checked for checkbox/radio/file, "
                   "non-empty value for text-like/date-time).", ["html5.4.10.5"]),
    "4.10.5.3.5": ("user-agent", "Obligations: (1) multiple applies to email/file states; "
                   "(2) comma-separated email validity in multiple mode.", ["html5.4.10.5"]),
    "4.10.5.3.6": ("user-agent", "Obligations: (1) pattern applies to text/search/tel/url/"
                   "email states; compiled as a JavaScript regular expression with the 'v' "
                   "flag (2014 letter: per the RegExp grammar); (2) patternMismatch constraint "
                   "on the value.", ["html5.4.10.5"]),
    "4.10.5.3.7": ("user-agent", "Obligations: (1) min/max apply to the date-time/number/range "
                   "states with per-state parsing; (2) rangeOverflow/rangeUnderflow "
                   "constraints.", ["html5.4.10.5"]),
    "4.10.5.3.8": ("user-agent", "Obligations: (1) step applies to date-time/number/range "
                   "states; (2) stepMismatch constraint and the allowed-step algorithm.",
                   ["html5.4.10.5"]),
    "4.10.5.3.9": ("user-agent", "Obligations: (1) list references a datalist by id; "
                   "(2) the suggestions source list semantics.", ["html5.4.10.5"]),
    "4.10.5.3.10": ("user-agent", "Obligations: (1) placeholder applies to text-like states "
                    "with author constraints; (2) rendering is SS10.5.3.", ["html5.4.10.5"]),
    "4.10.5.4": ("user-agent",
                 "Obligations: (1) valueAsNumber/valueAsDate getters/setters with "
                 "InvalidStateError outside the numeric/date-time states; (2) stepUp/stepDown "
                 "with the allowed-value-step algorithm and step mismatch errors; (3) the "
                 "2014 letter's valueAsDate per-state semantics.",
                 ["html5.4.10.5"]),
    "4.10.5.5": ("user-agent",
                 "Obligations: (1) the input and change event firing rules (input on value "
                 "changes; change on commit; the activation state firing order); (2) the "
                 "input event's non-cancelable form for the defined states.",
                 ["html5.4.10.5"]),
    "4.10.6": ("user-agent",
               "Obligations: (1) HTMLButtonElement interface (autofocus, disabled, form, "
               "formAction/formEnctype/formMethod/formNoValidate/formTarget with URL-decomposed "
               "reflection, name, type (submit default), value); (2) the type state table "
               "(submit/reset/button) with submit activation running the form-submission "
               "algorithm; (3) constraint validation exemption for type=submit/reset/button.",
               ["html5.4.10.6"]),
    "4.10.7": ("user-agent",
               "Obligations: (1) HTMLSelectElement interface (autocomplete, autofocus, "
               "disabled, form, multiple, name, required, size, type, options "
               "(HTMLOptionsCollection), length, item, namedItem, add, remove, selectedOptions, "
               "selectedIndex, selectedOptions liveness, value); (2) the selectedness and "
               "display-size processing; (3) option element creation during parsing; (4) "
               "constraint validation (suffering from being missing when required and no "
               "selected option).", ["html5.4.10.7"]),
    "4.10.8": ("user-agent",
               "Obligations: (1) HTMLDataListElement interface; (2) the datalist's option "
               "children are the suggestions for inputs with matching list attribute; (3) "
               "datalist content is not rendered.",
               ["html5.4.10.8"]),
    "4.10.9": ("user-agent",
               "Obligations: (1) HTMLOptGroupElement interface (disabled, label); (2) optgroup "
               "grouping of options in select's options list.", ["html5.4.10.9"]),
    "4.10.10": ("user-agent",
                "Obligations: (1) HTMLOptionElement interface (disabled, form, label, "
                "defaultSelected/selected, selectedness, value/text with the text "
                "normalisation rules, index); (2) the Option() constructor (Option(text, value, "
                "defaultSelected, selected)); (3) option selectedness/group semantics.",
                ["html5.4.10.10"]),
    "4.10.11": ("user-agent",
                "Obligations: (1) HTMLTextAreaElement interface (autocomplete, cols, "
                "dirname, disabled, form, maxLength, minLength, name, placeholder, readOnly, "
                "required, rows, wrap, type, defaultValue, value with raw-value/dirty-flag "
                "semantics, textLength, willValidate, validity, validationMessage, "
                "checkValidity, reportValidity, setCustomValidity, select/"
                "selectionStart/End/Direction, setSelectionRange, setRangeText); (2) the value "
                "sanitization (strip newlines); (3) the tooLong/tooShort constraints.",
                ["html5.4.10.11"]),
    "4.10.12": ("user-agent",
                "Obligations: (1) HTMLKeygenElement interface (autofocus, challenge, disabled, "
                "form, keytype, name, type); (2) keygen is a form-associated, submittable "
                "element whose submission adds the generated key pair (the 2014 REC keeps "
                "keygen in the forms chapter); (3) no vendored upstream test exists — the "
                "fixture is authored with the forms package at Milestone 4 (plan's published "
                "decision).", ["html5.4.10.12"]),
    "4.10.13": ("user-agent",
                "Obligations: (1) HTMLOutputElement interface (htmlFor (DOMSettableTokenList), "
                "form, name, type, defaultValue, value, willValidate (false), validity, "
                "validationMessage, checkValidity, reportValidity, setCustomValidity); (2) "
                "output is not submittable.", ["html5.4.10.13"]),
    "4.10.14": ("user-agent",
                "Obligations: (1) HTMLProgressElement interface (value, max, position "
                "(indeterminate when no value), labels); (2) the max attribute is a float "
                "> 0 with default 1; (3) clamping of value into [0, max].",
                ["html5.4.10.14"]),
    "4.10.15": ("user-agent",
                "Obligations: (1) HTMLMeterElement interface (value, min, max, low, high, "
                "optimum with the clamping and gauge-region semantics, labels); (2) the "
                "default/invalid values (min 0, max 1, others follow).", ["html5.4.10.15"]),
    "4.10.16": ("user-agent",
                "Obligations: (1) HTMLFieldSetElement interface (disabled, form, name, type, "
                "elements (HTMLFormControlsCollection of its form-associated descendants), "
                "willValidate (false), validity, checkValidity, reportValidity, "
                "setCustomValidity, validationMessage); (2) the disabled semantics — the "
                "fieldset's disabled state blocks its descendant controls' constraint "
                "validation and interactivity (first legend child exempt).",
                ["html5.4.10.16"]),
    "4.10.17": ("user-agent",
                "Obligations: (1) HTMLLegendElement interface (form); (2) legend's role inside "
                "fieldset is rendering material (SS10.3.13).", ["html5.4.10.17"]),
    "4.10.18": ("user-agent",
                "Obligations: (1) a form control's value (the value definition per control); "
                "(2) mutability (mutable definition; readonly/disabled exemption in "
                "constraint validation); (3) association of controls and forms — the form "
                "owner algorithm (form attribute wins; else nearest ancestor form; reset "
                "reassociation), the elements collection membership and the "
                "reset/listed/labelable/submittable category tables.",
                ["html5.4.10.18"]),
    "4.10.18.1": ("user-agent", "Obligations: (1) the per-control 'value' definition consumed "
                  "by submission/validation; carried in each control's inventory.",
                  ["html5.4.10.18"]),
    "4.10.18.2": ("user-agent", "Obligations: (1) the mutable definition — a control is NOT "
                  "mutable when readonly or disabled or a hidden/checkbox/radio/button state — "
                  "consumed by the input/textarea setters and the editing behaviour.",
                  ["html5.4.10.18"]),
    "4.10.18.3": ("user-agent", "Obligations: (1) the form-owner algorithm (form attribute "
                  "reference; else nearest ancestor form; reset of the tree changes "
                  "reassociation); (2) the elements collection lists the owner's listed "
                  "controls in tree order.", ["html5.4.10.18"]),
    "4.10.19": ("informative", "Structural introduction; obligations are SS4.10.19.1-4.10.19.8.",
                []),
    "4.10.19.1": ("user-agent", "Obligations: (1) the name attribute's value participates in "
                  "the form data set and named access (no constraint beyond non-empty); "
                  "(2) reflection.", ["html5.4.10.19"]),
    "4.10.19.2": ("user-agent", "Obligations: (1) dirname contributes the element's "
                  "directionality as a submission field for input/textarea when the attribute "
                  "is present and the control's directionality applies.",
                  ["html5.4.10.19"]),
    "4.10.19.3": ("user-agent", "Obligations: (1) maxlength parsing (valid non-negative "
                  "integer) and the tooLong constraint semantics for input/textarea.",
                  ["html5.4.10.19"]),
    "4.10.19.4": ("user-agent", "Obligations: (1) minlength parsing and the tooShort "
                  "constraint semantics.", ["html5.4.10.19"]),
    "4.10.19.5": ("user-agent", "Obligations: (1) the disabled attribute's boolean semantics; "
                  "(2) disabled controls are barred from constraint validation, do not fire "
                  "click-derived activation, and are excluded from the form data set "
                  "(via SS4.10.22.4).", ["html5.4.10.19"]),
    "4.10.19.6": ("user-agent", "Obligations: (1) form attribute association overriding the "
                  "ancestor rule (mapped at SS4.10.18.3); (2) formaction/formenctype/"
                  "formmethod/formnovalidate/formtarget on submit buttons mirror the form "
                  "element's attributes for that submission.",
                  ["html5.4.10.19"]),
    "4.10.19.7": ("user-agent", "Obligations: (1) autofocus — on element insertion into a "
                  "document, run the focusing steps when the document is still loading and no "
                  "higher-priority autofocus candidate exists.", ["html5.4.10.19"]),
    "4.10.19.8": ("user-agent", "Obligations: (1) the autocomplete attribute state table "
                  "(on/off + autofill detail tokens) with the invalid-value-default 'default' "
                  "and the per-control autofill processing; (2) the attribute applies to "
                  "text-like inputs, select and textarea.",
                  ["html5.4.10.19"]),
    "4.10.20": ("user-agent",
                "Obligations: (1) the select()/selectionStart/selectionEnd/selectionDirection "
                "IDL for text-like controls with the exact text-control selection semantics; "
                "(2) setSelectionRange() (index clamping, direction argument); (3) setRangeText "
                "(replacement mode argument); (4) the select event firing; (5) the exceptions "
                "for non-text-like controls (InvalidStateError).", ["html5.4.10.20"]),
    "4.10.21": ("informative", "Structural introduction to constraints; obligations are "
                "SS4.10.21.1-4.10.21.3 (4.10.21.4 is a security note).", []),
    "4.10.21.1": ("user-agent", "Obligations: (1) the constraint-validation model definitions "
                  "(barred from constraint validation, suffering from being missing/type "
                  "mismatch/pattern mismatch/too long/too short/range underflow/overflow/step "
                  "mismatch/bad input/incomplete).", ["html5.4.10.21"]),
    "4.10.21.2": ("user-agent", "Obligations: (1) constraint validation runs when the user "
                  "agent is asked to validate (per form submission and the API); (2) the "
                  "validation bubbles per form and per element.", ["html5.4.10.21"]),
    "4.10.21.3": ("user-agent", "Obligations: (1) the constraint validation API — willValidate, "
                  "validity (ValidityState with the eleven flags + validationMessage), "
                  "checkValidity() (firing invalid events and the form's cancellation), "
                  "reportValidity() (firing invalid + reporting to the user), "
                  "setCustomValidity(); (2) ValidityState is immutable.", ["html5.4.10.21"]),
    "4.10.21.4": ("informative", "Security note on client-side validation (no UA "
                  "obligation).", []),
    "4.10.22": ("informative", "Structural introduction to form submission; obligations are "
                "SS4.10.22.2-4.10.22.8.", []),
    "4.10.22.1": ("informative", "Tutorial introduction to form submission.", []),
    "4.10.22.2": ("user-agent", "Obligations: (1) implicit submission — pressing Enter in a "
                  "text-like control submits the form's default button or the first submit "
                  "button; multi-line controls excluded.", ["html5.4.10.22"]),
    "4.10.22.3": ("user-agent", "Obligations: (1) the form submission algorithm — validate, "
                  "fire submit/SubmitEvent, build and mutate the form data set, resolve the "
                  "action, apply method/target/enctype, and navigate; (2) formnovalidate/"
                  "formtarget/formmethod/formaction overrides.", ["html5.4.10.22"]),
    "4.10.22.4": ("user-agent", "Obligations: (1) constructing the form data set — entry "
                  "ordering, disabled/no-name/file/checkbox-radio/hidden/submitter entries, "
                  "the charset and submit entries, and the dirname field.",
                  ["html5.4.10.22"]),
    "4.10.22.5": ("user-agent", "Obligations: (1) selecting a form submission encoding "
                  "(application/x-www-form-urlencoded default, multipart/form-data for file "
                  "entries with POST, text/plain) and the _charset_ field.",
                  ["html5.4.10.22"]),
    "4.10.22.6": ("user-agent", "Obligations: (1) the urlencoded serialization algorithm "
                  "(percent-encoding per the 2014 letter, space to '+', name/value ordering).",
                  ["html5.4.10.22"]),
    "4.10.22.7": ("user-agent", "Obligations: (1) the multipart/form-data serialization "
                  "(boundary generation, content-disposition parts, _charset_ handling).",
                  ["html5.4.10.22"]),
    "4.10.22.8": ("user-agent", "Obligations: (1) the text/plain serialization (raw name="
                  "value pairs).", ["html5.4.10.22"]),
    "4.10.23": ("user-agent", "Obligations: (1) the reset algorithm — resettable controls "
                  "return to their default (dirty flags cleared, value from the content "
                  "attribute, checkedness restored), the reset event fires cancelably; (2) "
                  "input type=reset/button activation resets the form owner.",
                  ["html5.4.10.23"]),
})

REQUIREMENTS.update({
    "html5.4.10": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Chapter-level entry; decomposed to "
                 "html5.4.10.3-4.10.23 (including the new 4.10.18-4.10.23 entries). Recorded as "
                 "the mapped justification for its empty test list.",
    },
    "html5.4.10.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLFormElement "
                 "reflection (action/enctype/method/target/name/acceptCharset/autocomplete/"
                 "noValidate with URL-decomposed reflection) — mapped: html/semantics/forms/"
                 "the-form-element/form-action-reflection.html and form-action-reflection-with-"
                 "base-url.html; (2) elements collection (HTMLFormControlsCollection with "
                 "named/indexed access) — mapped: form-elements-nameditem-01.html, "
                 "form-elements-sameobject.html, form-indexed-element.html; (3) submit()/"
                 "requestSubmit()/reset()/checkValidity()/reportValidity() — mapped: "
                 "form-requestsubmit.html, form-checkvalidity.html; (4) autocomplete — mapped: "
                 "form-autocomplete.html; (5) form owner association — mapped: html/semantics/"
                 "forms/form-control-infrastructure/form_attribute.html and association.window.js. "
                 "Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-form-element/form-action-reflection.html",
             "assertion": "Form attribute reflection incl. URL decomposition"},
            {"suite": "wpt", "path": "html/semantics/forms/the-form-element/form-elements-sameobject.html",
             "assertion": "elements collection named access"},
            {"suite": "wpt", "path": "html/semantics/forms/the-form-element/form-requestsubmit.html",
             "assertion": "requestSubmit() runs the submission algorithm"},
            {"suite": "wpt", "path": "html/semantics/forms/form-control-infrastructure/form_attribute.html",
             "assertion": "form attribute association"},
        ],
    },
    "html5.4.10.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) labeled control "
                 "algorithm — mapped: html/semantics/forms/the-label-element/labelable-elements."
                 "html and label-attributes.sub.html; (2) activation forwarding — mapped: "
                 "proxy-click-to-associated-element.html and clicking-interactive-content.html; "
                 "(3) focus forwarding — mapped: forward-focus-to-associated-element.html. "
                 "Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-label-element/labelable-elements.html",
             "assertion": "Labelable element list"},
            {"suite": "wpt", "path": "html/semantics/forms/the-label-element/proxy-click-to-associated-element.html",
             "assertion": "Label click forwards to the labeled control"},
            {"suite": "wpt", "path": "html/semantics/forms/the-label-element/forward-focus-to-associated-element.html",
             "assertion": "Label focus forwards to the labeled control"},
        ],
    },
    "html5.4.10.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) per-state value "
                 "sanitization — mapped: html/semantics/forms/the-input-element/input-value.html "
                 "(if vendored) else the measured per-state cluster html/semantics/forms/"
                 "the-input-element/ (date.html, email.html, color.html, number/valueAsNumber "
                 "cases); (2) per-state validity — mapped: html/semantics/forms/constraints/"
                 "form-validation-validity-*.html; (3) activation per state — mapped: "
                 "checkbox.html, radio.html? (the-input-element/activation cases), "
                 "button.html; (4) value/checked dirty-flag semantics — mapped: "
                 "defaultValue-clobbering.html and dynamic-value-update.html; (5) "
                 "valueAsNumber/stepUp/stepDown — mapped: input-stepup.html, input-stepdown.html; "
                 "(6) cloning steps — mapped: cloning-steps.html; (7) files/FileList — mapped: "
                 "files.html; (8) list attribute — mapped: input-list.html; (9) maxlength "
                 "constraints — mapped: constraints/input-maxlength-emoji.html; (10) pattern — "
                 "mapped: constraints/input-pattern-dynamic-value.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/checkbox.html",
             "assertion": "Checkbox state value/checkedness semantics"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/email.html",
             "assertion": "Email state validity and sanitization"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/color.html",
             "assertion": "Color state sanitization and validity"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/date.html",
             "assertion": "Date state value semantics"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/input-stepup.html",
             "assertion": "stepUp uses the allowed-value-step algorithm"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/input-stepdown.html",
             "assertion": "stepDown uses the allowed-value-step algorithm"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/cloning-steps.html",
             "assertion": "Input cloning steps carry value and checkedness"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/files.html",
             "assertion": "File state files/FileList semantics"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/input-list.html",
             "assertion": "list attribute resolves the datalist"},
            {"suite": "wpt", "path": "html/semantics/forms/constraints/input-maxlength-emoji.html",
             "assertion": "maxlength counts code points"},
            {"suite": "wpt", "path": "html/semantics/forms/constraints/input-pattern-dynamic-value.html",
             "assertion": "pattern constraint applies to the current value"},
        ],
    },
    "html5.4.10.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLButtonElement "
                 "reflection and the type state table — mapped: html/semantics/forms/"
                 "the-button-element/button-type.html and button-type-enumerated-ascii-case-"
                 "insensitive.html; (2) submit activation — mapped: button-click-submits.html; "
                 "(3) constraint validation interface — mapped: button-validity.html, "
                 "button-checkvalidity.html? (button-setcustomvalidity.html), "
                 "button-willvalidate.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-button-element/button-type.html",
             "assertion": "type attribute states and reflection"},
            {"suite": "wpt", "path": "html/semantics/forms/the-button-element/button-click-submits.html",
             "assertion": "Submit button activation submits the form"},
            {"suite": "wpt", "path": "html/semantics/forms/the-button-element/button-validity.html",
             "assertion": "Button validity API surface"},
        ],
    },
    "html5.4.10.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLSelectElement "
                 "interface and options collection — mapped: html/semantics/forms/"
                 "the-select-element/common-HTMLOptionsCollection.html, "
                 "common-HTMLOptionsCollection-add.html, common-HTMLOptionsCollection-namedItem.html; "
                 "(2) selectedness/value/selectedIndex/selectedOptions — mapped: the-select-"
                 "element/ (selectedOptions and value cases); (3) required valueMissing — "
                 "mapped: html/semantics/forms/constraints/form-validation-validity-valueMissing.html. "
                 "Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-select-element/common-HTMLOptionsCollection.html",
             "assertion": "select.options HTMLOptionsCollection semantics"},
            {"suite": "wpt", "path": "html/semantics/forms/constraints/form-validation-validity-valueMissing.html",
             "assertion": "required select valueMissing"},
        ],
    },
    "html5.4.10.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) datalist options as "
                 "suggestions for the list attribute — mapped: html/semantics/forms/"
                 "the-datalist-element/datalistoptions.html; (2) datalist content not rendered "
                 "— mapped: input-text-datalist-appearance.html (rendering-level; the "
                 "display:none UA rule is SS10.3.1). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-datalist-element/datalistoptions.html",
             "assertion": "datalist option suggestions"},
        ],
    },
    "html5.4.10.9": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLOptGroupElement "
                 "reflection (disabled/label) and grouping in the options list — mapped: "
                 "html/semantics/forms/the-optgroup-element/optgroup-removal.window.js and the "
                 "select-element options ordering cases; no dedicated optgroup reflection case "
                 "vendored — named reason 'no vendored coverage; obligation recorded'. Status "
                 "stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-optgroup-element/optgroup-removal.window.js",
             "assertion": "optgroup removal updates the options collection"},
        ],
    },
    "html5.4.10.10": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLOptionElement "
                 "interface (value/text/label/selected/index with text normalisation) — mapped: "
                 "html/semantics/forms/the-option-element/option-value.html, option-text-"
                 "setter.html, option-text-label.html, option-label.html, option-index.html, "
                 "option-selected.html; (2) the Option() constructor — mapped: option-element-"
                 "constructor.html; (3) option form association — mapped: option-form.html. "
                 "Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-option-element/option-value.html",
             "assertion": "option value semantics (value attribute else text)"},
            {"suite": "wpt", "path": "html/semantics/forms/the-option-element/option-text-setter.html",
             "assertion": "text setter replaces children with one Text node"},
            {"suite": "wpt", "path": "html/semantics/forms/the-option-element/option-element-constructor.html",
             "assertion": "Option() constructor"},
        ],
    },
    "html5.4.10.11": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLTextAreaElement "
                 "interface incl. value dirty-flag and defaultValue — mapped: html/semantics/"
                 "forms/the-textarea-element/ (defaultValue and value cases); (2) value "
                 "sanitization (strip newlines) — mapped: the-textarea-element/ value cases; "
                 "(3) constraints — mapped: html/semantics/forms/constraints/"
                 "form-validation-validity-tooLong.html (textarea case). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-textarea-element/cloning-steps.html",
             "assertion": "textarea interface and cloning surface"},
            {"suite": "wpt", "path": "html/semantics/forms/constraints/form-validation-validity-textarea-defaultValue.html",
             "assertion": "textarea defaultValue interaction with validity"},
        ],
    },
    "html5.4.10.12": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLKeygenElement "
                 "interface and keygen's form association; (2) keygen participates in form "
                 "submission with the generated key. No vendored upstream test exists (upstream "
                 "removed keygen) — named reason 'no vendored coverage; fixture authored with "
                 "the Milestone 4 forms package per the plan's published decision'. Status "
                 "stays untested.",
    },
    "html5.4.10.13": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLOutputElement "
                 "interface (htmlFor DOMSettableTokenList, value/defaultValue, willValidate "
                 "false) — mapped: html/semantics/forms/the-output-element/output.html and "
                 "output-validity.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-output-element/output.html",
             "assertion": "output interface surface"},
        ],
    },
    "html5.4.10.14": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLProgressElement "
                 "interface (value/max/position with indeterminate semantics) — mapped: "
                 "html/semantics/forms/the-progress-element/progress.html and "
                 "progress-max-setting.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-progress-element/progress.html",
             "assertion": "progress interface and clamping"},
        ],
    },
    "html5.4.10.15": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLMeterElement "
                 "interface (value/min/max/low/high/optimum clamping) — mapped: html/semantics/"
                 "forms/the-meter-element/meter.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-meter-element/meter.html",
             "assertion": "meter interface and gauge-region semantics"},
        ],
    },
    "html5.4.10.16": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLFieldSetElement "
                 "interface (elements collection, willValidate false) — mapped: html/semantics/"
                 "forms/the-fieldset-element/HTMLFieldSetElement.html; (2) the disabled "
                 "semantics over descendants — mapped: disabled-001.html. Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-fieldset-element/HTMLFieldSetElement.html",
             "assertion": "fieldset interface surface"},
            {"suite": "wpt", "path": "html/semantics/forms/the-fieldset-element/disabled-001.html",
             "assertion": "fieldset disabled blocks descendant controls"},
        ],
    },
    "html5.4.10.17": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch). Obligations: (1) HTMLLegendElement "
                 "interface (form) — mapped: html/semantics/forms/the-legend-element/"
                 "legend-form.html and HTMLLegendElement.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/the-legend-element/legend-form.html",
             "assertion": "legend.form resolves the fieldset's owner"},
        ],
    },
    "html5.4.10.18": {
        "clause": "4.10.18",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/forms.html#form-control-infrastructure",
        "title": "Form control infrastructure",
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch; new requirement keyed to the section). "
                 "Obligations: (1) form owner algorithm (form attribute; else nearest ancestor "
                 "form; reassociation on reset) — mapped: html/semantics/forms/form-control-"
                 "infrastructure/form_owner_and_table.html and association.window.js; (2) the "
                 "elements collection membership and tree order — mapped: html/semantics/forms/"
                 "the-form-element/form-elements-filter.html; (3) mutability definition "
                 "consumed by the value setters and constraint validation — carried by "
                 "html5.4.10.5's mappings. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/form-control-infrastructure/form_owner_and_table.html",
             "assertion": "form owner resolution around table restructuring"},
            {"suite": "wpt", "path": "html/semantics/forms/form-control-infrastructure/association.window.js",
             "assertion": "form association mutations"},
            {"suite": "wpt", "path": "html/semantics/forms/the-form-element/form-elements-filter.html",
             "assertion": "elements collection lists the owner's listed controls"},
        ],
        "implementationAreas": ["Lite/Scripting/Dom/JsElement.cs", "Lite/Scripting/Dom/JsFormData.cs"],
    },
    "html5.4.10.19": {
        "clause": "4.10.19",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/forms.html#attributes-common-to-form-controls",
        "title": "Attributes common to form controls",
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch; new requirement keyed to the section). "
                 "Obligations: (1) name reflection and form-data-set participation — mapped: "
                 "html/semantics/forms/attributes-common-to-form-controls/ (named controls); "
                 "(2) dirname — mapped: dirname-ltr.html and dirname-rtl-auto.html; (3) "
                 "maxlength/minlength constraints — mapped: html/semantics/forms/constraints/"
                 "form-validation-validity-tooLong.html and -tooShort.html; (4) disabled "
                 "semantics — mapped: disabled-elements-01.html; (5) form* submit-button "
                 "attributes — mapped: formaction.html and formAction_document_address.html; "
                 "(6) autofocus focusing steps — mapped: named reason 'no vendored 2014 case; "
                 "the autofocus focus tests live under html/interaction/focus/'; (7) "
                 "autocomplete state table — mapped: html/semantics/forms/the-form-element/"
                 "form-autocomplete.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/attributes-common-to-form-controls/dirname-ltr.html",
             "assertion": "dirname submits the control's directionality"},
            {"suite": "wpt", "path": "html/semantics/forms/attributes-common-to-form-controls/disabled-elements-01.html",
             "assertion": "disabled attribute semantics"},
            {"suite": "wpt", "path": "html/semantics/forms/attributes-common-to-form-controls/formaction.html",
             "assertion": "submit-button formaction override"},
            {"suite": "wpt", "path": "html/semantics/forms/constraints/form-validation-validity-tooLong.html",
             "assertion": "maxlength tooLong constraint"},
            {"suite": "wpt", "path": "html/semantics/forms/the-form-element/form-autocomplete.html",
             "assertion": "autocomplete attribute processing"},
        ],
        "implementationAreas": ["Lite/Scripting/Dom/JsElement.cs", "Lite/Interaction"],
    },
    "html5.4.10.20": {
        "clause": "4.10.20",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/forms.html#textFieldSelection",
        "title": "APIs for the text field selections",
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch; new requirement keyed to the section). "
                 "Obligations: (1) select()/selectionStart/selectionEnd/selectionDirection "
                 "semantics — mapped: html/semantics/forms/textfieldselection/selection.html and "
                 "selection-start-end.html; (2) setSelectionRange — mapped: setSelectionRange.html "
                 "and textfieldselection-setSelectionRange.html; (3) setRangeText — mapped: "
                 "textfieldselection-setRangeText.html; (4) select event — mapped: select-event."
                 "html; (5) InvalidStateError for non-text-like controls — mapped: selection-not-"
                 "application.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/textfieldselection/selection-start-end.html",
             "assertion": "selectionStart/End semantics"},
            {"suite": "wpt", "path": "html/semantics/forms/textfieldselection/setSelectionRange.html",
             "assertion": "setSelectionRange clamping and direction"},
            {"suite": "wpt", "path": "html/semantics/forms/textfieldselection/textfieldselection-setRangeText.html",
             "assertion": "setRangeText replacement modes"},
            {"suite": "wpt", "path": "html/semantics/forms/textfieldselection/selection-not-application.html",
             "assertion": "Non-text-like controls raise InvalidStateError"},
        ],
        "implementationAreas": ["Lite/Scripting/Dom/JsElement.cs", "Lite/Interaction"],
    },
    "html5.4.10.21": {
        "clause": "4.10.21",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/forms.html#constraints",
        "title": "Constraints",
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch; new requirement keyed to the section). "
                 "Obligations: (1) the constraint definitions (valueMissing, typeMismatch, "
                 "patternMismatch, tooLong, tooShort, rangeUnderflow/Overflow, stepMismatch, "
                 "badInput) — mapped: html/semantics/forms/constraints/form-validation-validity-"
                 "*.html family; (2) the constraint validation API (willValidate/validity/"
                 "validationMessage/checkValidity/reportValidity/setCustomValidity) — mapped: "
                 "form-validation-checkValidity.html, form-validation-reportValidity.html, "
                 "form-validation-willValidate.html, the-input-element/input-setcustomvalidity."
                 "html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/constraints/form-validation-checkValidity.html",
             "assertion": "checkValidity fires invalid and returns the validation result"},
            {"suite": "wpt", "path": "html/semantics/forms/constraints/form-validation-reportValidity.html",
             "assertion": "reportValidity reports and fires invalid"},
            {"suite": "wpt", "path": "html/semantics/forms/constraints/form-validation-willValidate.html",
             "assertion": "willValidate semantics"},
            {"suite": "wpt", "path": "html/semantics/forms/the-input-element/input-setcustomvalidity.html",
             "assertion": "setCustomValidity drives customError"},
        ],
        "implementationAreas": ["Lite/Scripting/Dom/JsElement.cs", "Lite/Scripting/Dom/JsFormData.cs"],
    },
    "html5.4.10.22": {
        "clause": "4.10.22",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/forms.html#form-submission-0",
        "title": "Form submission",
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch; new requirement keyed to the section). "
                 "Obligations: (1) implicit submission — mapped: html/semantics/forms/"
                 "form-submission-0/SubmitEvent.window.js and form-double-submit-default-action.html (the "
                 "submit-path tests; no dedicated Enter-key case vendored — the keyboard path is the "
                 "testdriver route); (2) the form submission algorithm "
                 "and the submit/SubmitEvent dispatch — mapped: form-submission-algorithm.html, "
                 "SubmitEvent.window.js, form-double-submit-preventdefault.html; (3) "
                 "constructing the form data set — mapped: constructing-form-data-set.html; "
                 "(4) encodings — mapped: action-encoding.html and the FileAPI "
                 "send-file-form*.html multipart cases; (5) form data set entries (charset/"
                 "submitter/dirname) — mapped: form-data-set-usv.html and the SS4.10.19.2 "
                 "dirname cases. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/form-submission-0/form-submission-algorithm.html",
             "assertion": "The form submission algorithm"},
            {"suite": "wpt", "path": "html/semantics/forms/form-submission-0/constructing-form-data-set.html",
             "assertion": "Form data set construction"},
            {"suite": "wpt", "path": "html/semantics/forms/form-submission-0/action-encoding.html",
             "assertion": "Submission encodings"},
            {"suite": "wpt", "path": "FileAPI/file/send-file-form.html",
             "assertion": "multipart/form-data file submission"},
        ],
        "implementationAreas": ["Lite/Scripting/Dom/JsFormData.cs", "Lite/Network", "Lite/Scripting/Dom/JsElement.cs"],
    },
    "html5.4.10.23": {
        "clause": "4.10.23",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/forms.html#resetting-a-form",
        "title": "Resetting a form",
        "notes": "Reviewed 2026-11-18 (H10 SS4.10 batch; new requirement keyed to the section). "
                 "Obligations: (1) the reset algorithm (dirty flags cleared, defaults restored, "
                 "cancelable reset event) — mapped: html/semantics/forms/resetting-a-form/"
                 "reset-form.html and reset-event.html; (2) reset-button activation — mapped: "
                 "reset-form-2.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/resetting-a-form/reset-form.html",
             "assertion": "reset() restores defaults"},
            {"suite": "wpt", "path": "html/semantics/forms/resetting-a-form/reset-event.html",
             "assertion": "cancelable reset event"},
        ],
        "implementationAreas": ["Lite/Scripting/Dom/JsElement.cs", "Lite/Scripting/Dom/JsFormData.cs"],
    },
})

# ---------------------------------------------------------------------------
# Batch 4 — chapter 4.11 (Scripting) + 4.12-4.14, reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "4.11": ("informative", "Structural introduction to scripting; the obligations are "
             "SS4.11.1-4.11.4.", []),
    "4.11.1": ("user-agent",
               "Obligations: (1) HTMLScriptElement interface (src/type/charset/async/defer/"
               "crossOrigin/text reflection) — mapped through the script-element test family "
               "and the unit script tests; (2) type semantics — empty or absent type is "
               "text/javascript; unknown-type content is a data block that is not executed; "
               "(3) script execution modes — in-position (parser-blocking), defer (after "
               "parsing, in order), async (as available); (4) src fetch uses the potentially "
               "CORS-enabled fetch with crossorigin; (5) script content restrictions and "
               "script documentation are authoring material (SS4.11.1.2/4.11.1.3).",
               ["html5.4.11.1"]),
    "4.11.1.1": ("informative", "Scripting-language vocabulary ('text/javascript' is the "
                 "default; other types are data blocks unless an applicable specification "
                 "defines them); authoring guidance.", []),
    "4.11.1.2": ("author", "Script content restrictions (comment-like syntax, escaping script "
                 "data); validator material; the parser-side raw-text handling is SS8.2.5.2.",
                 []),
    "4.11.1.3": ("author", "Inline documentation for external scripts (script documentation "
                 "block authoring rules).", []),
    "4.11.1.4": ("informative", "Interaction of script elements and XSLT (conditional on XSLT "
                 "support; no applicable obligation in this profile — SS2.2.4).", []),
    "4.11.2": ("user-agent",
               "Obligations: (1) in HTML documents with scripting DISABLED the noscript "
               "element's content is parsed and rendered; with scripting ENABLED it is parsed "
               "as raw text that is not rendered (SS8.2.5.2 parser handling); (2) in XHTML, "
               "noscript has no special handling.", ["html5.4.11.2"]),
    "4.11.3": ("user-agent",
               "Obligations: (1) template contents are owned by a separate template-contents-"
               "owner document (inert: scripts do not run, media does not load); (2) parsing "
               "places content in a DocumentFragment (content attribute); (3) cloning steps "
               "copy the contents; (4) the UA stylesheet hides template (display:none); "
               "(5) serialization additions for XHTML.", ["html5.4.11.3"]),
    "4.11.3.1": ("informative", "Interaction of template elements with XSLT and XPath "
                 "(conditional on XSLT/XPath support; no applicable obligation in this "
                 "profile).", []),
    "4.11.4": ("mixed",
               "Obligations: (1) the canvas element's size attributes (width 300/height 150 "
               "defaults, parsing, reflection) and the bitmap; (2) getContext context modes — "
               "'2d' per the Canvas 2D Context dependency (html5.profile.dependency.canvas-2d-"
               "context), unknown/invalid context ids return null; (3) toDataURL/toBlob "
               "serialization and the origin-clean flag; (4) canvas fallback content is not "
               "rendered or focusable.", ["html5.4.11.4"]),
    "4.11.4.1": ("informative", "Colour spaces and colour correction notes for canvas "
                 "bitmaps; the 2D-context drawing obligations are the excluded Canvas 2D "
                 "dependency.", []),
    "4.11.4.2": ("informative", "Serializing bitmaps to a file (toDataURL/toBlob note; the "
                 "obligation is carried at SS4.11.4's inventory).", []),
    "4.11.4.3": ("user-agent",
                 "Obligations: (1) the origin-clean flag — reading pixels or serialising a "
                 "tainted canvas throws SecurityError — named reason 'canvas 2D context "
                 "dependency excluded; the element-level flag recorded for the engine track'.",
                 ["html5.4.11.4"]),
    "4.12": ("author", "Common idioms without dedicated elements (subheadings, breadcrumbs, "
             "tag clouds, conversations, footnotes) — authoring patterns with examples; no "
             "user-agent obligation.", []),
    "4.12.1": ("author", "Subheadings/subtitles/alternative titles pattern (hgroup idiom).", []),
    "4.12.2": ("author", "Bread crumb navigation pattern.", []),
    "4.12.3": ("author", "Tag cloud pattern.", []),
    "4.12.4": ("author", "Conversations pattern (dt/dd idiom).", []),
    "4.12.5": ("author", "Footnotes pattern.", []),
    "4.13": ("user-agent",
             "Obligations: (1) a form control that is disabled must prevent any click events "
             "queued on the user interaction task source from being dispatched on the element; "
             "(2) disabled form-associated elements are barred from constraint validation, "
             "excluded from the form data set and not focusable; (3) elements disabled by a "
             "fieldset's disabled state behave the same.", ["html5.4.13"]),
    "4.14": ("user-agent",
             "Obligations: (1) the selector-matching definitions for HTML elements — the "
             "pseudo-classes :link, :visited, :active, :hover, :focus, :enabled, :disabled, "
             ":checked, :indeterminate, :default, :valid, :invalid, :in-range, :out-of-range, "
             ":required, :optional, :read-only, :read-write, :dir(), :lang() bind per the "
             "state tables here (the selector engine itself is the CSS dependency).",
             ["html5.4.14"]),
    "4.14.1": ("user-agent",
               "Obligations: (1) attribute selectors on HTML documents match ASCII case-"
               "insensitively for the listed attributes — named reason 'selector engine "
               "surface; exercised via the css21 dependency's selector tests'.",
               ["html5.4.14"]),
    "4.14.2": ("user-agent",
               "Obligations: (1) the defined pseudo-class bindings for HTML elements — :"
               "checked/:default/:dir() and the form-state pseudo-classes; :link/:visited — "
               "named reason 'the visited/unvisited distinction is outside the headless scope "
               "(published decision); :link matches hyperlinks'.", ["html5.4.14"]),
})

REQUIREMENTS.update({
    "html5.4.11": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.11 batch). Chapter-level entry; decomposed to "
                 "html5.4.11.1-4.11.4. Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.4.11.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.11 batch). Obligations: (1) HTMLScriptElement "
                 "reflection — mapped: html/semantics/scripting-1/the-script-element/ "
                 "reflection cases (script-defer.html covers defer reflection; src/type/async "
                 "reflection via the execution-timing family); unit Lite.Tests/WebApiTests.cs"
                 "#ScriptElements_AreDomReachableAndHeadExists; (2) type data-block semantics — "
                 "mapped: html/semantics/scripting-1/the-script-element/script-type-and-"
                 "language-js.html (js executes; non-JS types are data blocks) and "
                 "script-for-event.html (the for/event legacy attributes); (3) execution "
                 "modes — mapped: script-defer.html, html/semantics/scripting-1/the-script-"
                 "element/async_001.htm and the execution-timing/001.html family; (4) src "
                 "fetch incl. data: URLs — mapped: data-url.html; (5) emptyish script "
                 "elements — mapped: emptyish-script-elements.html. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/WebApiTests.cs#ScriptElements_AreDomReachableAndHeadExists",
             "assertion": "Script elements are DOM-reachable and execute in position"},
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-script-element/script-defer.html",
             "assertion": "defer scripts run after parsing in document order"},
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-script-element/async_001.htm",
             "assertion": "async scripts execute as available"},
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-script-element/script-type-and-language-js.html",
             "assertion": "type/language semantics for JavaScript"},
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-script-element/data-url.html",
             "assertion": "src fetch handles data: URLs"},
        ],
    },
    "html5.4.11.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.11 batch). Obligations: (1) noscript rendering "
                 "vs scripting-flag parsing — mapped: html/semantics/scripting-1/"
                 "the-noscript-element/non-html-noscript.html (XHTML: no special handling) and "
                 "the parse corpus (html/syntax/parsing/resources/ noscript cases, incl. the "
                 "documented AngleSharp noscript scripting-flag deviation recorded in "
                 "html5-conformance.md). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-noscript-element/non-html-noscript.html",
             "assertion": "noscript outside HTML documents has no special handling"},
        ],
    },
    "html5.4.11.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.11 batch). Obligations: (1) template contents "
                 "owner document (inert contents) — mapped: html/semantics/scripting-1/"
                 "the-template-element/definitions/template-contents-owner-document-type.html; "
                 "(2) parsing into content fragment — mapped: additions-to-parsing-xhtml-"
                 "documents/tag-name.xhtml and template-child-nodes.html; (3) cloning — "
                 "mapped: additions-to-the-steps-to-clone-a-node/template-clone-children.html "
                 "and templates-copy-document-owner.html; (4) UA stylesheet display:none — "
                 "mapped: additions-to-the-css-user-agent-style-sheet/"
                 "css-user-agent-style-sheet-test-001.html; (5) serialization — mapped: "
                 "additions-to-serializing-xhtml-documents/outerhtml.html. Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-template-element/definitions/template-contents-owner-document-type.html",
             "assertion": "Template contents owner document type"},
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-template-element/additions-to-the-steps-to-clone-a-node/template-clone-children.html",
             "assertion": "Template cloning copies contents"},
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-template-element/additions-to-the-css-user-agent-style-sheet/css-user-agent-style-sheet-test-001.html",
             "assertion": "template is display:none in the UA sheet"},
        ],
    },
    "html5.4.11.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.11 batch). Obligations: (1) canvas size "
                 "attributes and bitmap — mapped: html/semantics/embedded-content/"
                 "the-canvas-element/ (size/reflection cases); (2) getContext context modes "
                 "(unknown ids return null; case-sensitive '2d') — mapped: context.casesensitive."
                 "html, context.unrecognised.badname.html; the 2D-context surface itself is "
                 "the excluded Canvas 2D dependency (html5.profile.dependency.canvas-2d-"
                 "context; Lite implements it as a later-era extension measured by the "
                 "canvas-2D package's regressions); (3) toDataURL/toBlob serialization — "
                 "mapped: the-canvas-element/ toDataURL cases; (4) origin-clean SecurityError "
                 "— named reason 'canvas 2D dependency excluded; flag recorded for the engine "
                 "track'. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-canvas-element/context.casesensitive.html",
             "assertion": "getContext id matching is case-sensitive"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-canvas-element/context.unrecognised.badname.html",
             "assertion": "Unrecognised context ids return null"},
            {"suite": "unit", "path": "Lite.Tests/CanvasContextTests.cs#SaveRestore_CarriesStylesNotJustTheTransform",
             "assertion": "Canvas 2D state semantics (later-era extension coverage)"},
        ],
    },
    "html5.4.12": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.11 batch). Section 4.12 common idioms are "
                 "authoring patterns; no user-agent obligation. Recorded as the mapped "
                 "justification for its empty test list.",
    },
    "html5.4.13": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.11 batch). Obligations: (1) disabled elements "
                 "block click dispatch — mapped: html/semantics/forms/attributes-common-to-form-"
                 "controls/disabled-elements-01.html; (2) fieldset-disabled descendants — "
                 "mapped: html/semantics/forms/the-fieldset-element/disabled-001.html. Status "
                 "stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/forms/attributes-common-to-form-controls/disabled-elements-01.html",
             "assertion": "Disabled elements block clicks and interaction"},
            {"suite": "wpt", "path": "html/semantics/forms/the-fieldset-element/disabled-001.html",
             "assertion": "Fieldset-disabled descendants behave as disabled"},
        ],
    },
    "html5.4.14": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.11 batch). Obligations: (1) the HTML pseudo-"
                 "class bindings — mapped: html/semantics/selectors/pseudo-classes/checked.html, "
                 "default.html, dir.html, active-disabled.html; (2) :enabled/:disabled/:"
                 "required/:optional/:valid/:invalid/:in-range/:out-of-range bind to the form-"
                 "control state — mapped through the same family (the selector engine is the "
                 "CSS dependency; the css21 track measures selector matching); (3) :link/:"
                 "visited — named reason 'the visited/unvisited distinction is outside the "
                 "headless scope per the published decision; :link matching is exercised by "
                 "the link-colour hint work'. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/selectors/pseudo-classes/checked.html",
             "assertion": ":checked binds to checkedness"},
            {"suite": "wpt", "path": "html/semantics/selectors/pseudo-classes/default.html",
             "assertion": ":default binds to default controls"},
            {"suite": "wpt", "path": "html/semantics/selectors/pseudo-classes/dir.html",
             "assertion": ":dir() binds to directionality"},
        ],
    },
})


# ---------------------------------------------------------------------------
# Batch 5 — chapter 4.5 (Text-level semantics) + 4.6 (Edits), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "4.5": ("informative", "Structural introduction to text-level semantics.", []),
    "4.5.1": ("user-agent",
              "Obligations: (1) an a element with an href is a hyperlink whose processing is "
              "SS4.8.1-4.8.2 (download, target, rel, hreflang, type attributes on the "
              "hyperlink); (2) HTMLAnchorElement interface — href with URL decomposition, "
              "target, download, rel/hreflang/type reflection, text getter/setter, the "
              "stringifier, and the legacy reflected members (charset/coords/shape/name "
              "per SS11.3.4); (3) the download attribute's download-the-hyperlink semantics.",
              ["html5.4.5.1"]),
    "4.5.2": ("author", "em element semantics (stress emphasis); no user-agent obligation "
              "beyond phrasing.", []),
    "4.5.3": ("author", "strong element semantics (importance).", []),
    "4.5.4": ("author", "small element semantics (side comments).", []),
    "4.5.5": ("author", "s element semantics (inaccurate text).", []),
    "4.5.6": ("author", "cite element semantics (title of a work).", []),
    "4.5.7": ("mixed",
              "Obligations: (1) the q element's cite content attribute is a URL pointing to a "
              "source document (author constraint; UA-side re-resolution per SS2.5.3 base "
              "URL change steps); (2) HTMLQuoteElement interface (cite reflection) — carried "
              "at html5.3.2's reflection inventory; the quotation marks are rendering "
              "(SS10.3.6).", ["html5.4.5.7"]),
    "4.5.8": ("author", "dfn element semantics (defining instance).", []),
    "4.5.9": ("author", "abbr element semantics (abbreviation; title expands).", []),
    "4.5.10": ("mixed",
               "Obligations: (1) the data element's value attribute is the machine-readable "
               "form (author constraint); (2) HTMLDataElement interface (value reflection) — "
               "carried at html5.3.2's reflection inventory.", ["html5.4.5.10"]),
    "4.5.11": ("mixed",
               "Obligations: (1) the datetime attribute's validity per SS2.4.5 (author "
               "constraint); (2) HTMLTimeElement interface — dateTime reflection and "
               "valueAsDate (null when the datetime attribute is absent or invalid).",
               ["html5.4.5.11"]),
    "4.5.12": ("author", "code element semantics.", []),
    "4.5.13": ("author", "var element semantics.", []),
    "4.5.14": ("author", "samp element semantics.", []),
    "4.5.15": ("author", "kbd element semantics.", []),
    "4.5.16": ("author", "sub/sup element semantics (subscripts/superscripts).", []),
    "4.5.17": ("author", "i element semantics (alternate voice).", []),
    "4.5.18": ("author", "b element semantics (stylistically offset text).", []),
    "4.5.19": ("author", "u element semantics (unarticulated annotation).", []),
    "4.5.20": ("author", "mark element semantics (relevance highlight).", []),
    "4.5.21": ("author",
               "Ruby annotation authoring structure (ruby/rt/rp semantics); the rendering "
               "obligations are SS10.3.4/10.4 and the parse corpus's ruby cases carry the "
               "parser handling.", []),
    "4.5.22": ("author", "rb element authoring rules.", []),
    "4.5.23": ("author", "rt element authoring rules.", []),
    "4.5.24": ("author", "rtc element authoring rules.", []),
    "4.5.25": ("author", "rp element authoring rules.", []),
    "4.5.26": ("user-agent",
               "Obligations: (1) the bdi element isolates its contents for the bidirectional "
               "algorithm (UA must treat it as an isolate per SS3.2.6.2) and its auto-"
               "directionality is computed from the content per the directionality algorithm.",
               ["html5.4.5.26"]),
    "4.5.27": ("user-agent",
               "Obligations: (1) the bdo element overrides directionality per its dir "
               "attribute (explicit directionality override; the attribute is required for "
               "conformance on bdo).", ["html5.4.5.27"]),
    "4.5.28": ("author", "span element semantics (generic container).", []),
    "4.5.29": ("user-agent",
               "Obligations: (1) the br element represents a line break (rendering per "
               "SS10.3.4) and participates in the bidirectional algorithm per SS3.2.6.2.",
               ["html5.4.5.29"]),
    "4.5.30": ("author", "wbr element semantics (line-breaking opportunity); rendering per "
               "SS10.3.4.", []),
    "4.5.31": ("informative", "Usage summary table (authoring).", []),
    "4.6": ("informative", "Structural introduction to edits.", []),
    "4.6.1": ("mixed",
              "Obligations: (1) HTMLModElement interface (cite, datetime reflection) on ins "
              "— carried at html5.3.2's reflection inventory; (2) the cite attribute is a "
              "URL and datetime is a global date-and-time string (author constraints).",
              ["html5.4.6.1"]),
    "4.6.2": ("mixed",
              "Obligations: (1) HTMLModElement interface on del (same members) — carried at "
              "html5.3.2's reflection inventory; (2) del semantics (removed text) are "
              "authoring.", ["html5.4.6.2"]),
    "4.6.3": ("author", "cite/datetime author constraints common to ins and del.", []),
    "4.6.4": ("author", "Edits and paragraphs authoring rules.", []),
    "4.6.5": ("author", "Edits and lists authoring rules.", []),
    "4.6.6": ("author", "Edits and tables authoring rules.", []),
})

REQUIREMENTS.update({
    "html5.4.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Chapter-level entry; decomposed to "
                 "html5.4.5.1-4.5.30. Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.4.5.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Obligations: (1) hyperlink "
                 "processing — carried at html5.4.8's inventory (SS4.8.1-4.8.2); (2) "
                 "HTMLAnchorElement interface (URL decomposition, text, stringifier) — mapped: "
                 "html/semantics/text-level-semantics/the-a-element/a-stringifier.html, "
                 "a.text-getter-01.html, a.text-setter-01.html, a-type.historical.html; "
                 "(3) download attribute — mapped: a-download-click.html. Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-a-element/a-stringifier.html",
             "assertion": "a element stringifier returns the href"},
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-a-element/a.text-getter-01.html",
             "assertion": "text getter semantics"},
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-a-element/a.text-setter-01.html",
             "assertion": "text setter semantics"},
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-a-element/a-download-click.html",
             "assertion": "download attribute click handling"},
        ],
    },
    "html5.4.5.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Obligation: (1) the q element's cite "
                 "attribute reflection and base-URL re-resolution — mapped: named reason 'no "
                 "dedicated vendored q case; the cite reflection is carried at html5.3.2's "
                 "reflection inventory and the base URL change steps at html5.2.5'. Status "
                 "stays untested.",
    },
    "html5.4.5.10": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Obligation: (1) HTMLDataElement "
                 "value reflection — mapped: named reason 'no dedicated vendored data-element "
                 "case; reflection carried at html5.3.2's reflection inventory'. Status stays "
                 "untested.",
    },
    "html5.4.5.11": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Obligations: (1) HTMLTimeElement "
                 "interface (dateTime reflection, valueAsDate null for absent/invalid) — "
                 "mapped: html/semantics/text-level-semantics/the-time-element/001.html; "
                 "(2) datetime validity per SS2.4.5 (author constraint). Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-time-element/001.html",
             "assertion": "time element datetime/valueAsDate semantics"},
        ],
    },
    "html5.4.5.26": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Obligation: (1) bdi isolation and "
                 "auto-directionality — mapped: html/semantics/text-level-semantics/"
                 "the-bdi-element/bdi-auto-dir-default.html and the bdi-neutral-* family. "
                 "Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-bdi-element/bdi-auto-dir-default.html",
             "assertion": "bdi auto-directionality default"},
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-bdi-element/bdi-neutral-to-number-following-1.html",
             "assertion": "bdi neutral characters resolve against the isolate"},
        ],
    },
    "html5.4.5.27": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Obligation: (1) bdo directionality "
                 "override — mapped: html/semantics/text-level-semantics/the-bdo-element/"
                 "bdo-override.html and bdo-ltr.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-bdo-element/bdo-override.html",
             "assertion": "bdo overrides directionality per dir"},
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-bdo-element/bdo-ltr.html",
             "assertion": "bdo ltr override"},
        ],
    },
    "html5.4.5.29": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Obligations: (1) br line-break "
                 "rendering — carried at html5.10.3's inventory (SS10.3.4); (2) br bidi "
                 "handling — mapped: html/semantics/text-level-semantics/the-br-element/"
                 "br-bidi.html and br-bidi-in-inline-ancestors.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-br-element/br-bidi.html",
             "assertion": "br participates in the bidirectional algorithm"},
        ],
    },
    "html5.4.5.30": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.5 batch). Obligations: (1) wbr "
                 "line-breaking-opportunity semantics — mapped: html/semantics/text-level-"
                 "semantics/the-wbr-element/wbr-element.html; rendering carried at "
                 "html5.10.3. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/text-level-semantics/the-wbr-element/wbr-element.html",
             "assertion": "wbr element semantics"},
        ],
    },
    "html5.4.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.6 batch). Chapter-level entry; decomposed to "
                 "html5.4.6.1-4.6.2. Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.4.6.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.6 batch). Obligations: (1) HTMLModElement "
                 "cite/datetime reflection on ins — mapped: named reason 'no dedicated "
                 "vendored ins case; reflection carried at html5.3.2's reflection inventory'; "
                 "(2) cite/datetime validity (author constraints). Status stays untested.",
    },
    "html5.4.6.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.6 batch). Obligations: (1) HTMLModElement "
                 "cite/datetime reflection on del — mapped: named reason 'no dedicated "
                 "vendored del case; reflection carried at html5.3.2's reflection inventory'. "
                 "Status stays untested.",
    },
})


# ---------------------------------------------------------------------------
# Batch 6 — chapter 4.7 (Embedded content) + 4.8 (Links) + 4.9 (Tabular data),
# reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "4.7": ("informative", "Structural introduction to embedded content.", []),
    "4.7.1": ("user-agent",
              "Obligations: (1) the image loading processing model — src/srcset sizes decode, "
              "the available-images state machine, decode/event firing — mapped: html/"
              "semantics/embedded-content/the-img-element/available-images.html, "
              "available-images-onload.html, data-url.html, 404-response-with-actual-image-"
              "data.html; (2) alt text and fallback (broken-image handling; alt contributes "
              "the accessible label — authoring rules at SS4.7.1.1) — mapped: "
              "update-the-image-data? (the loading cluster); (3) the Image() constructor and "
              "HTMLImageElement interface (src/alt/sizes/useMap/ismap/width/height/"
              "complete/currentSrc/naturalWidth/Height reflection) — mapped: Image-constructor."
              "html and the reflection cluster; (4) img's dimension attributes — mapped at "
              "html5.4.7.16.", ["html5.4.7.1"]),
    "4.7.1.1": ("author", "Requirements for providing text alternatives for images — author "
                "guidance and conformance-checker material; the UA side is the alt handling "
                "at html5.4.7.1's inventory.", []),
    "4.7.1.1.1": ("author", "Examples of scenarios benefiting from text alternatives.", []),
    "4.7.1.1.2": ("author", "General guidelines for alt text.", []),
    "4.7.1.1.3": ("author", "A link or button containing nothing but an image.", []),
    "4.7.1.1.4": ("author", "Graphical representations (charts, diagrams, maps).", []),
    "4.7.1.1.5": ("author", "Images of text.", []),
    "4.7.1.1.6": ("author", "Images that include text.", []),
    "4.7.1.1.7": ("author", "Images that enhance themes or subject matter.", []),
    "4.7.1.1.8": ("author", "A graphical representation of surrounding text.", []),
    "4.7.1.1.9": ("author", "Purely decorative images (alt=\"\").", []),
    "4.7.1.1.10": ("author", "Inline images.", []),
    "4.7.1.1.11": ("author", "A group of images forming a single larger picture (no links).", []),
    "4.7.1.1.12": ("author", "Image maps alt guidance.", []),
    "4.7.1.1.13": ("author", "A group of images forming a single larger picture with links.", []),
    "4.7.1.1.14": ("author", "Images of pictures.", []),
    "4.7.1.1.15": ("author", "Webcam images.", []),
    "4.7.1.1.16": ("author", "When a text alternative is not available at publication.", []),
    "4.7.1.1.17": ("author", "An image not intended for the user.", []),
    "4.7.1.1.18": ("author", "Icon images.", []),
    "4.7.1.1.19": ("author", "Logos, insignia, flags, emblems.", []),
    "4.7.1.1.20": ("author", "CAPTCHA images.", []),
    "4.7.1.1.21": ("author", "Guidance for markup generators.", []),
    "4.7.1.1.22": ("author", "Guidance for conformance checkers.", []),
    "4.7.2": ("user-agent",
              "Obligations: (1) nested browsing context creation — the iframe's initial about:"
              "blank document (the load pipeline and load event) — mapped: html/semantics/"
              "embedded-content/the-iframe-element/iframe-load-event.html and the curated "
              "lite/html5/iframe-initial-document.html (html5.4.7.2.iframe-initial-document); "
              "(2) src/srcdoc processing and the about:srcdoc address — mapped: iframe-"
              "initially-empty-is-updated.html; (3) name/target, allowfullscreen, sandbox, "
              "and the HTMLIFrameElement interface (contentDocument/contentWindow when "
              "same-origin, width/height reflection) — mapped: iframe-load-event.html, "
              "content_document_changes_only_after_load_matures.html; (4) cross-origin "
              "contentDocument access returns null — mapped: document-getters-return-null-for-"
              "cross-origin.html (the origins-and-sandbox package's regressions).",
              ["html5.4.7.2"]),
    "4.7.3": ("mixed",
              "Obligations: (1) HTMLEmbedElement interface (src/type/width/height reflection) "
              "— mapped: html/semantics/embedded-content/the-embed-element/embed-dimension.html; "
              "(2) embed content processing (fetch and display the plugin/type-handled "
              "resource; changed-src refetch) — mapped: embed-change-src.html; (3) embed is "
              "not fallback-ignoring inside object — mapped: embed-in-object-fallback-2.html; "
              "(4) plugin rendering itself sits with the plugin content model (SS5.6.7); no "
              "plugin system exists in this engine — recorded as the published gap.",
              ["html5.4.7.3"]),
    "4.7.4": ("user-agent",
              "Obligations: (1) HTMLObjectElement interface (data/type/name/useMap/width/"
              "height/contentDocument/contentWindow/validity surface) — mapped: html/"
              "semantics/embedded-content/the-object-element/object-attributes.html and "
              "object-constraint-validation.html; (2) object processing — fetch data, type "
              "determination, nested fallback content when load fails — mapped: "
              "object-handler.html and embed-in-object-fallback-image.html; (3) object "
              "document same-origin exposure — mapped: document-getters-return-null-for-cross-"
              "origin.html; (4) form association and submission of object-as-control — named "
              "reason 'no vendored case; carried by the forms submission inventory'.",
              ["html5.4.7.4"]),
    "4.7.5": ("author",
              "Obligations: (1) param must be empty and appear as a child of object before "
              "fallback content (author constraint); (2) HTMLParamElement interface (name/"
              "value reflection) — named reason 'param has no dedicated vendored case; "
              "reflection carried at html5.3.2's reflection inventory'. The object "
              "processing that reads params is mapped at html5.4.7.4.", ["html5.4.7.4"]),
    "4.7.6": ("user-agent",
              "Obligations: (1) HTMLVideoElement interface (width/height/videoWidth/"
              "videoHeight/poster/playsInline? (post-2014) reflection) — mapped: html/"
              "semantics/embedded-content/the-video-element/ (width/height and videoWidth "
              "cases); (2) the media element loading/playing model is SS4.7.10 — mapped "
              "there; (3) poster presentation — named reason 'rendering; manual evidence'.",
              ["html5.4.7.6"]),
    "4.7.7": ("user-agent",
              "Obligations: (1) HTMLAudioElement interface and the Audio() constructor — "
              "mapped: html/semantics/embedded-content/media-elements/loading-the-media-"
              "resource/resource-selection-invoke-audio-constructor.html and "
              "-no-src.html; (2) the media element model is SS4.7.10 — mapped there.",
              ["html5.4.7.7"]),
    "4.7.8": ("user-agent",
              "Obligations: (1) HTMLSourceElement interface (src/type/media/srcset? sizes? "
              "(post-2014 for img) reflection); (2) source as a media-resource candidate in "
              "the resource selection algorithm (SS4.7.10.5) — mapped: html/semantics/"
              "embedded-content/media-elements/loading-the-media-resource/"
              "resource-selection-candidate-*.html.", ["html5.4.7.8"]),
    "4.7.9": ("user-agent",
              "Obligations: (1) HTMLTrackElement interface (kind/src/srclang/label/default "
              "reflection, readyState, track getter) — mapped: html/semantics/embedded-content/"
              "media-elements/track/track-element/ (interface and load cases); (2) timed text "
              "track model (SS4.7.10.12) — mapped at html5.4.7.10.", ["html5.4.7.9"]),
    "4.7.10": ("user-agent",
               "Obligations: (1) the resource selection algorithm (await stable state, "
               "candidate selection, network state machine) — mapped: html/semantics/"
               "embedded-content/media-elements/loading-the-media-resource/ (resource-selection-"
               "candidate-*, load-events-networkState.html); (2) the ready states and the "
               "loadedmetadata/canplay/... event sequence — mapped: media-elements/ (readyState "
               "and event cases); (3) playback (play/pause/loop/autoplay, timeupdate/seeking/"
               "seeked/ended) — mapped: media-elements/audio_loop_seek_to_eos.html and the "
               "readyState/event families; (4) HTMLMediaElement interface (src/currentSrc, "
               "networkState, buffered, currentTime/duration, seekable/playable ranges, "
               "volume/muted, error codes) — mapped: media-elements/error-codes/error.html and "
               "audio_volume_check.html; (5) the MediaController/mediagroup 2014 semantics — "
               "named reason 'the media 2014-semantics package records the cluster; no "
               "separate vendored controller case asserted'.", ["html5.4.7.10"]),
    "4.7.10.1": ("user-agent", "Obligations: the MediaError codes (MEDIA_ERR_ABORTED/"
                 "NETWORK/DECODE/SRC_NOT_SUPPORTED) and the error getter — mapped: html/"
                 "semantics/embedded-content/media-elements/error-codes/error.html.",
                 ["html5.4.7.10"]),
    "4.7.10.2": ("user-agent", "Obligations: src/currentSrc/sync-with-server semantics — "
                 "mapped: media-elements/loading-the-media-resource/resource-selection-"
                 "currentSrc.html.", ["html5.4.7.10"]),
    "4.7.10.3": ("author", "MIME type definitions for media (author constraints; the sniffing "
                 "is SS2.6.4).", []),
    "4.7.10.4": ("user-agent", "Obligations: networkState enumeration and transitions — "
                 "mapped: media-elements/loading-the-media-resource/load-events-networkState."
                 "html.", ["html5.4.7.10"]),
    "4.7.10.5": ("user-agent", "Obligations: the resource selection/load algorithm — mapped: "
                 "media-elements/loading-the-media-resource/ family.", ["html5.4.7.10"]),
    "4.7.10.6": ("user-agent", "Obligations: offsets (currentTime/duration/seekable) — "
                 "mapped: media-elements/ (duration/seek cases); named reason 'media "
                 "2014-semantics package owns the measured cluster'.", ["html5.4.7.10"]),
    "4.7.10.7": ("user-agent", "Obligations: ready states (HAVE_NOTHING..HAVE_ENOUGH_DATA) — "
                 "mapped: media-elements/readyState_during_*.html.",
                 ["html5.4.7.10"]),
    "4.7.10.8": ("user-agent", "Obligations: playing (play/pause/loop/autoplay) — mapped: "
                 "media-elements/ (play cases; autoplay-*-permissions-policy are post-target "
                 "policy variants).", ["html5.4.7.10"]),
    "4.7.10.9": ("user-agent", "Obligations: seeking (seek algorithm, seeking/seeked/timeupdate) "
                 "— mapped: media-elements/ (seek cases).", ["html5.4.7.10"]),
    "4.7.10.10": ("user-agent", "Obligations: AudioTrackList/VideoTrackList — mapped: named "
                  "reason 'audio/video track lists have no dedicated vendored 2014 case; "
                  "media package records them'.", ["html5.4.7.10"]),
    "4.7.10.10.1": ("user-agent", "Obligations: AudioTrack/VideoTrack interfaces — named "
                    "reason 'no vendored coverage; media package records'.", ["html5.4.7.10"]),
    "4.7.10.10.2": ("author", "Selecting tracks declaratively (authoring attributes).", []),
    "4.7.10.11": ("user-agent", "Obligations: synchronising media via MediaController — named "
                  "reason 'media 2014-semantics package; no vendored controller case'.",
                  ["html5.4.7.10"]),
    "4.7.10.11.1": ("informative", "Introduction to media controllers (tutorial).", []),
    "4.7.10.11.2": ("user-agent", "Obligations: MediaController interface — named reason 'no "
                    "vendored coverage; media package records'.", ["html5.4.7.10"]),
    "4.7.10.11.3": ("user-agent", "Obligations: mediagroup attribute controller assignment — "
                    "named reason 'no vendored coverage; media package records'.",
                    ["html5.4.7.10"]),
    "4.7.10.12": ("user-agent", "Obligations: the timed text track model (track kinds, modes, "
                  "cues) — mapped: media-elements/track/track-element/ (the 144-case track "
                  "family).", ["html5.4.7.10"]),
    "4.7.10.12.1": ("user-agent", "Obligations: text track model (modes/cue lists) — mapped "
                    "via the track family.", ["html5.4.7.10"]),
    "4.7.10.12.2": ("user-agent", "Obligations: in-band text track sourcing — named reason "
                    "'no in-band media backend; recorded'.", ["html5.4.7.10"]),
    "4.7.10.12.3": ("user-agent", "Obligations: out-of-band track sourcing from track "
                    "elements — mapped via the track family.", ["html5.4.7.10"]),
    "4.7.10.12.4": ("informative", "Guidelines for exposing cues (implementation guidance).", []),
    "4.7.10.12.5": ("user-agent", "Obligations: the text track API (TextTrack, TextTrackCue, "
                    "TextTrackList) — mapped via the track family.", ["html5.4.7.10"]),
    "4.7.10.12.6": ("author", "Text tracks describing chapters (authoring).", []),
    "4.7.10.12.7": ("user-agent", "Obligations: text track event definitions (cuechange etc.) "
                    "— mapped via the track family.", ["html5.4.7.10"]),
    "4.7.10.13": ("user-agent", "Obligations: the media element user interface (controls "
                  "attribute; UI is browser chrome per the profile boundary; the controls "
                  "IDL and the rendering are SS10.5) — mapped: media-elements/"
                  "audio_controls_present-manual.html (manual-evidence row).",
                  ["html5.4.7.10"]),
    "4.7.10.14": ("user-agent", "Obligations: TimeRanges — mapped: named reason 'no dedicated "
                  "vendored TimeRanges case; media package records'.", ["html5.4.7.10"]),
    "4.7.10.15": ("user-agent", "Obligations: the media event definitions (loadstart/"
                  "progress/suspend/abort/error/emptied/stalled/loadedmetadata/loadeddata/"
                  "canplay/canplaythrough/playing/waiting/seeking/seeked/ended/durationchange/"
                  "timeupdate/play/pause/ratechange/volumechange) — mapped: media-elements/ "
                  "event families.", ["html5.4.7.10"]),
    "4.7.10.16": ("informative", "Event summary table (non-normative recap).", []),
    "4.7.10.17": ("user-agent", "Obligations: media security/privacy notes (cross-origin "
                  "media exposure; the CORS requirement on media resources) — named reason "
                  "'network-side; recorded'.", ["html5.4.7.10"]),
    "4.7.10.18": ("informative", "Best practices for authors (informative).", []),
    "4.7.10.19": ("informative", "Best practices for implementors (informative).", []),
    "4.7.11": ("user-agent",
               "Obligations: (1) HTMLMapElement interface (areas collection, name) — mapped: "
               "named reason 'no dedicated HTMLMapElement case vendored; the map processing "
               "model cases cover the behaviour'; (2) the map element associates an image map "
               "with an img/object via usemap (SS4.7.13.2) — mapped: html/semantics/"
               "embedded-content/image-maps/image-map-processing-model/hash-name-reference.html.",
               ["html5.4.7.11"]),
    "4.7.12": ("user-agent",
               "Obligations: (1) HTMLAreaElement interface (href/target/download/rel/hreflang/"
               "type reflection with URL decomposition, shape/coords, alt) — mapped: html/"
               "semantics/embedded-content/the-area-element/area-stringifier.html, area-shape."
               "html, area-coords.html, area-download-click.html; (2) area activation runs the "
               "hyperlink/area processing model — mapped: area-processing.html.",
               ["html5.4.7.12"]),
    "4.7.13": ("user-agent",
               "Obligations: image maps processing — usemap resolution (hash-name reference "
               "per SS2.4.9), area geometry (shape/coords parsing), hit-testing and the "
               "fallback hyperlinks — mapped: html/semantics/embedded-content/image-maps/"
               "image-map-processing-model/hash-name-reference.html and -dynamic.html; "
               "pointer hit-testing itself is the interaction route.", ["html5.4.7.13"]),
    "4.7.13.1": ("author", "Image map authoring rules (shape/coords syntax constraints).", []),
    "4.7.13.2": ("user-agent",
                 "Obligations: the image map processing model — finding the first matching "
                 "area (hit-testing over the map's areas), the usemap case-sensitivity rules "
                 "(compatibility caseless name match), and the dynamic re-resolution — "
                 "mapped: html/semantics/embedded-content/image-maps/image-map-processing-"
                 "model/hash-name-reference-id-update.html and usemap-casing cases (the-img-"
                 "element/usemap-casing.html).", ["html5.4.7.13"]),
    "4.7.14": ("mixed",
               "Obligations: MathML elements parse in foreign content (SS8.2.5.5 carries the "
               "parser obligations; the parse corpus's math.dat cases are the evidence) and "
               "the MathML rendering/interface obligations are the MathML dependency's — "
               "mapped as the dependency per clause.", ["html5.4.7.14"]),
    "4.7.15": ("mixed",
               "Obligations: SVG elements parse in foreign content (SS8.2.5.5; the parse "
               "corpus's svg.dat cases) and the SVG interface/rendering obligations are the "
               "SVG dependency's — the svg root's title/interface handling recorded; "
               "integration-point elements (foreignObject/desc/title) are parser state.",
               ["html5.4.7.15"]),
    "4.7.16": ("user-agent",
               "Obligations: (1) the width/height dimension attributes parse per SS2.4.4.4.6 "
               "(lists of dimensions; percentages) for img/embed/iframe/object/video/track? "
               "(the listed elements) — mapped: html/semantics/embedded-content/the-img-"
               "element/ (dimension reflection cases) and the-embed-element/"
               "embed-dimension.html; (2) the attributes map to presentational hints "
               "(SS10.4.3) — mapped at html5.10.4.3.", ["html5.4.7.16"]),
    "4.8": ("informative", "Structural introduction to links.", []),
    "4.8.1": ("mixed",
              "Obligations: (1) a and area create hyperlinks when they have href (processing "
              "at SS4.8.2); (2) the hyperlink annotation attributes (target/download/rel/"
              "hreflang/type for a and area) — mapped: html/semantics/embedded-content/"
              "the-area-element/area-processing.html.", ["html5.4.8"]),
    "4.8.2": ("user-agent",
              "Obligations: (1) following hyperlinks — the anchor activation/following "
              "algorithm (event fires, target resolution, navigate) — mapped: html/browsers/"
              "browsing-the-web/navigating-across-documents/ (navigation family) and "
              "html/semantics/embedded-content/the-area-element/area-processing.html; (2) "
              "target name resolution — mapped: html/browsers/windows/browsing-context-names/.",
              ["html5.4.8"]),
    "4.8.3": ("user-agent",
              "Obligations: (1) the download attribute — downloading resources instead of "
              "navigating (same-origin gate; the 2014 letter's cross-origin rules) — mapped: "
              "html/semantics/text-level-semantics/the-a-element/a-download-click.html and "
              "a-download-click-redirect-to-javascript.html.", ["html5.4.8"]),
    "4.8.4": ("mixed",
              "Obligations: (1) the link-type framework (rel attribute token sets, the "
              "external-resource hyperlinks vs annotations distinction, the link element "
              "processing for external resources) — mapped: html/semantics/document-metadata/"
              "the-link-element/ (29 cases); (2) per-type obligations are the child sections "
              "(icon and stylesheet carry real UA processing).", ["html5.4.8"]),
    "4.8.4.1": ("mixed", "alternate: alternate stylesheet selection is a UA obligation "
                "(the preferred/alternate set semantics) — mapped: html/semantics/"
                "document-metadata/the-link-element/ (stylesheet cases); feed discovery is "
                "UA-optional (chrome).", ["html5.4.8"]),
    "4.8.4.2": ("author", "author link type (author metadata; no UA processing).", []),
    "4.8.4.3": ("author", "bookmark link type (author metadata).", []),
    "4.8.4.4": ("author", "help link type (author metadata).", []),
    "4.8.4.5": ("user-agent", "icon: the UA fetches and uses the linked icon (favicon) — "
                "mapped: html/links/icon/ (3 cases) — the UI display itself is browser "
                "chrome.", ["html5.4.8"]),
    "4.8.4.6": ("author", "license link type (author metadata).", []),
    "4.8.4.7": ("author", "nofollow link type (author metadata).", []),
    "4.8.4.8": ("user-agent", "noreferrer: the UA must omit the Referer header and set no "
                "opener when following the link — mapped: named reason 'network-side; "
                "exercised via the navigation packages' noopener/noreferrer cases (html/"
                "browsers/the-window-object/window-open-noreferrer.html covers the opener "
                "half)'.", ["html5.4.8"]),
    "4.8.4.9": ("user-agent", "prefetch: a UA hint (fetching ahead is UA-optional) — named "
                "reason 'optional hint; no obligation beyond the fetch hook'.",
                ["html5.4.8"]),
    "4.8.4.10": ("author", "search link type (author metadata).", []),
    "4.8.4.11": ("user-agent", "stylesheet: fetch and apply the linked CSS (the resource "
                 "metadata processing model; blocking/failed-sheet semantics) — mapped: "
                 "html/links/stylesheet/ (3 cases) and html/semantics/document-metadata/"
                 "the-link-element/.", ["html5.4.8"]),
    "4.8.4.12": ("author", "tag link type (author metadata).", []),
    "4.8.4.13": ("author", "Sequential link types framework (next/prev authoring).", []),
    "4.8.4.13.1": ("author", "next link type (author metadata).", []),
    "4.8.4.13.2": ("author", "prev link type (author metadata).", []),
    "4.8.4.14": ("author", "Other link types via microformats/rel registries (authoring; "
                 "the extension rule).", []),
    "4.9": ("informative", "Structural introduction to tabular data.", []),
    "4.9.1": ("user-agent",
              "Obligations: (1) HTMLTableElement interface (caption/tHead/tFoot/tBodies/rows "
              "collections, createCaption/deleteCaption/createTBody/insertRow/deleteRow/"
              "createTFoot/deleteTFoot/createTHead/deleteTHead, border/summary (obsolete "
              "reflection per SS11.3.4), sortable? (post-2014) — mapped: html/semantics/"
              "tabular-data/the-table-element/ (12 cases); (2) the table model — the element "
              "must not contain block-level content outside cells (authoring); the table "
              "formation is SS4.9.12 — mapped there.", ["html5.4.9.1"]),
    "4.9.1.1": ("author", "Techniques for describing tables (authoring).", []),
    "4.9.1.2": ("author", "Techniques for table design (authoring).", []),
    "4.9.2": ("user-agent", "Obligations: HTMLTableCaptionElement interface — mapped: html/"
              "semantics/tabular-data/the-caption-element/ (1 case); caption rendering is "
              "SS10.3.9.", ["html5.4.9.2"]),
    "4.9.3": ("user-agent", "Obligations: HTMLTableColElement interface (span reflection) and "
              "the colgroup content model — mapped: named reason 'no dedicated colgroup "
              "interface case vendored; span parsing carried at html5.4.9.4'; rendering at "
              "SS10.3.9.", ["html5.4.9.3"]),
    "4.9.4": ("user-agent", "Obligations: col element's span attribute (valid non-negative "
              "integer > 0) — mapped: html/semantics/tabular-data/processing-model-1/"
              "col-span-limits.html.", ["html5.4.9.4"]),
    "4.9.5": ("user-agent", "Obligations: HTMLTableSectionElement interface (rows, "
              "insertRow/deleteRow) — mapped: html/semantics/tabular-data/the-tbody-element/ "
              "(3 cases).", ["html5.4.9.5"]),
    "4.9.6": ("user-agent", "Obligations: thead semantics/interface (same section interface) — "
              "mapped: html/semantics/tabular-data/the-thead-element/ (1 case).",
              ["html5.4.9.6"]),
    "4.9.7": ("user-agent", "Obligations: tfoot semantics/interface — mapped: html/semantics/"
              "tabular-data/the-tfoot-element/ (1 case).", ["html5.4.9.7"]),
    "4.9.8": ("user-agent", "Obligations: HTMLTableRowElement interface (rowIndex, "
              "sectionRowIndex, cells, insertCell/deleteCell) — mapped: html/semantics/"
              "tabular-data/the-tr-element/ (5 cases).", ["html5.4.9.8"]),
    "4.9.9": ("user-agent", "Obligations: HTMLTableCellElement interface on td (colSpan/"
              "rowSpan/cellIndex/headers) — mapped: html/semantics/tabular-data/"
              "attributes-common-to-td-and-th-elements/cellIndex.html.", ["html5.4.9.9"]),
    "4.9.10": ("user-agent", "Obligations: th element (scope/abbr/headers; the same table "
               "cell interface; th's header-cell role) — mapped: named reason 'scope/abbr "
               "reflection has no dedicated vendored case; recorded'.", ["html5.4.9.10"]),
    "4.9.11": ("user-agent",
               "Obligations: (1) colspan/rowspan parsing (valid non-negative integers; "
               "rowspan 0 means span-to-end-of-section per SS4.9.12) — mapped: html/"
               "semantics/tabular-data/processing-model-1/span-limits.html, rowspan-0.html, "
               "rowspan-0-quirks.html, col-span-limits.html; (2) headers attribute and the "
               "header-cell relationships (SS4.9.12.2) — mapped at html5.4.9.12.",
               ["html5.4.9.11"]),
    "4.9.12": ("user-agent",
               "Obligations: the table processing model — forming a table from the DOM "
               "(the table model algorithm with the span limits), forming the "
               "cell/header relationships, and the table's exposed model — mapped: html/"
               "semantics/tabular-data/processing-model-1/ (4 cases); the layout side is "
               "SS10.3.9 and the css21 track's table obligations.",
               ["html5.4.9.12"]),
    "4.9.12.1": ("user-agent", "Obligations: forming a table — the algorithm's row/colspan "
                 "slots, spans exceeding limits clamped (colspan cap 1000, rowspan cap "
                 "65534) — mapped: html/semantics/tabular-data/processing-model-1/"
                 "span-limits.html.", ["html5.4.9.12"]),
    "4.9.12.2": ("user-agent", "Obligations: forming relationships between data cells and "
                 "header cells (headers attribute resolution, the list of header cells) — "
                 "mapped: named reason 'no dedicated vendored headers-resolution case; "
                 "recorded'.", ["html5.4.9.12"]),
})

REQUIREMENTS.update({
    "html5.4.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Chapter-level entry; decomposed to "
                 "html5.4.7.1-4.7.16 (including the new 4.7.10 media-elements and 4.7.13 "
                 "image-maps entries). Recorded as the mapped justification for its empty "
                 "test list.",
    },
    "html5.4.7.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) the image loading "
                 "processing model and state machine — mapped: html/semantics/embedded-content/"
                 "the-img-element/available-images.html, available-images-onload.html, "
                 "data-url.html, 404-response-with-actual-image-data.html; (2) "
                 "HTMLImageElement interface and the Image() constructor — mapped: "
                 "Image-constructor.html and the element's reflection cluster; (3) alt/fallback "
                 "handling — the authoring rules are SS4.7.1.1 (authoring); the UA-side "
                 "broken-image handling mapped via the loading cluster; (4) lazy loading is "
                 "post-target (html5.4.7.2.iframe-lazy-loading-distance records the "
                 "equivalent iframe regression). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-img-element/available-images.html",
             "assertion": "Image loading state machine (complete/currentSrc)"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-img-element/available-images-onload.html",
             "assertion": "img load event firing"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-img-element/Image-constructor.html",
             "assertion": "Image() constructor semantics"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-img-element/data-url.html",
             "assertion": "data: URL image decoding"},
        ],
    },
    "html5.4.7.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) the initial "
                 "about:blank document and load pipeline — mapped: html/semantics/"
                 "embedded-content/the-iframe-element/iframe-load-event.html plus the curated "
                 "lite/html5/iframe-initial-document.html (the implemented "
                 "html5.4.7.2.iframe-initial-document requirement); (2) src/srcdoc — mapped: "
                 "iframe-initially-empty-is-updated.html; (3) contentDocument/contentWindow "
                 "same-origin rules — mapped: document-getters-return-null-for-cross-origin.html "
                 "(the origins-and-sandbox package's regressions); (4) nested browsing context "
                 "model — mapped at html5.5.1. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "lite/html5/iframe-initial-document.html",
             "assertion": "iframe without src or srcdoc has an initial HTML document"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-iframe-element/iframe-load-event.html",
             "assertion": "iframe load pipeline and event"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-iframe-element/document-getters-return-null-for-cross-origin.html",
             "assertion": "Cross-origin contentDocument returns null"},
        ],
    },
    "html5.4.7.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) HTMLEmbedElement "
                 "reflection — mapped: html/semantics/embedded-content/the-embed-element/"
                 "embed-dimension.html; (2) embed content processing and src-change refetch — "
                 "mapped: embed-change-src.html; (3) embed inside object fallback — mapped: "
                 "embed-in-object-fallback-2.html; (4) plugin rendering — the plugin content "
                 "model is SS5.6.7 (no plugin system in this engine; recorded gap). Status "
                 "stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-embed-element/embed-dimension.html",
             "assertion": "embed dimension attribute reflection"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-embed-element/embed-change-src.html",
             "assertion": "src change refetches"},
        ],
    },
    "html5.4.7.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) HTMLObjectElement "
                 "reflection — mapped: html/semantics/embedded-content/the-object-element/"
                 "object-attributes.html; (2) object processing/fallback — mapped: "
                 "object-handler.html and embed-in-object-fallback-image.html; (3) "
                 "contentDocument same-origin exposure — mapped: document-getters-return-null-"
                 "for-cross-origin.html; (4) constraint validation surface — mapped: "
                 "object-constraint-validation.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-object-element/object-attributes.html",
             "assertion": "object attribute reflection"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-object-element/object-handler.html",
             "assertion": "object data handling"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-object-element/document-getters-return-null-for-cross-origin.html",
             "assertion": "Cross-origin contentDocument returns null"},
        ],
    },
    "html5.4.7.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) HTMLVideoElement "
                 "interface — mapped: html/semantics/embedded-content/the-video-element/ "
                 "(interface cases); (2) the media processing model is html5.4.7.10's "
                 "inventory; (3) poster — named reason 'rendering; manual evidence'. Status "
                 "stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-video-element/intrinsic_sizes.htm",
             "assertion": "video intrinsic size semantics"},
        ],
    },
    "html5.4.7.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) HTMLAudioElement "
                 "and the Audio() constructor — mapped: html/semantics/embedded-content/"
                 "media-elements/loading-the-media-resource/resource-selection-invoke-audio-"
                 "constructor.html and -no-src.html; (2) the media processing model is "
                 "html5.4.7.10's inventory. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/media-elements/loading-the-media-resource/resource-selection-invoke-audio-constructor.html",
             "assertion": "Audio() constructor starts resource selection"},
        ],
    },
    "html5.4.7.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) HTMLSourceElement "
                 "reflection; (2) source as a resource-selection candidate — mapped: html/"
                 "semantics/embedded-content/media-elements/loading-the-media-resource/"
                 "resource-selection-candidate-insert-before.html and the candidate family. "
                 "Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/media-elements/loading-the-media-resource/resource-selection-candidate-insert-before.html",
             "assertion": "source elements join the candidate list"},
        ],
    },
    "html5.4.7.9": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) HTMLTrackElement "
                 "interface (kind/src/srclang/label/default, readyState, track) — mapped: "
                 "html/semantics/embedded-content/media-elements/track/track-element/"
                 "track-load-from-src-readyState.html and the 144-case track family; (2) the "
                 "timed text track model is html5.4.7.10's inventory. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/media-elements/track/track-element/track-load-from-src-readyState.html",
             "assertion": "track loading and readyState"},
        ],
    },
    "html5.4.7.11": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) the map element's "
                 "image-map association — mapped: html/semantics/embedded-content/image-maps/"
                 "image-map-processing-model/hash-name-reference.html; (2) HTMLMapElement "
                 "interface — mapped: named reason 'no dedicated HTMLMapElement case "
                 "vendored; behaviour covered by the processing model cases'. Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/image-maps/image-map-processing-model/hash-name-reference.html",
             "assertion": "usemap resolves the map by hash-name reference"},
        ],
    },
    "html5.4.7.12": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) HTMLAreaElement "
                 "interface (URL decomposition, shape/coords/alt/download) — mapped: html/"
                 "semantics/embedded-content/the-area-element/area-stringifier.html, "
                 "area-shape.html, area-coords.html, area-download-click.html; (2) area "
                 "activation — mapped: area-processing.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-area-element/area-stringifier.html",
             "assertion": "area stringifier returns the href"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-area-element/area-shape.html",
             "assertion": "shape attribute parsing"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-area-element/area-processing.html",
             "assertion": "area activation processing"},
        ],
    },
    "html5.4.7.15": {
        "clause": "4.7.15",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/embedded-content-0.html#svg",
        "title": "SVG",
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch; new requirement keyed to the section). "
                 "Obligations: (1) SVG parses in foreign content with the HTML/SVG "
                 "integration points — mapped: parse corpus html/syntax/parsing/resources/"
                 "svg.dat (the M2 corpus work) and foreign-fragment.dat; (2) the SVG DOM/"
                 "rendering obligations are the SVG dependency's — mapped as the dependency "
                 "per clause. Status stays untested.",
    },
    "html5.4.7.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch). Obligations: (1) param must be empty "
                 "and appear as a child of object before fallback content (author "
                 "constraint); (2) HTMLParamElement interface (name/value reflection) — "
                 "named reason 'param has no dedicated vendored case; reflection carried at "
                 "html5.3.2's reflection inventory'. The object processing that reads params "
                 "is mapped at html5.4.7.4. Status stays untested.",
    },
    "html5.4.7.16": {
        "clause": "4.7.16",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/embedded-content-0.html#dimension-attributes",
        "title": "Dimension attributes",
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch; new requirement keyed to the section). "
                 "Obligations: (1) dimension attribute "
                 "parsing (lists of dimensions per SS2.4.4.4.6) on img/embed/iframe/object/"
                 "video — mapped: html/semantics/embedded-content/the-embed-element/"
                 "embed-dimension.html and the img reflection cluster; (2) the presentational "
                 "hint mapping is SS10.4.3 — mapped at html5.10.4.3. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-embed-element/embed-dimension.html",
             "assertion": "Dimension attribute parsing and reflection"},
        ],
    },
    "html5.4.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.8 batch). Obligations: (1) following "
                 "hyperlinks (SS4.8.2) — mapped: html/browsers/browsing-the-web/navigating-"
                 "across-documents/ (navigation family) and html/browsers/windows/"
                 "browsing-context-names/; (2) downloading resources (SS4.8.3) — mapped: "
                 "html/semantics/text-level-semantics/the-a-element/a-download-click.html; "
                 "(3) link types (SS4.8.4) — icon mapped: html/links/icon/; stylesheet "
                 "mapped: html/links/stylesheet/; noreferrer — named reason 'network-side; "
                 "opener half mapped at html/browsers/the-window-object/window-open-"
                 "noreferrer.html'; the annotation-only link types (author/.../tag/next/"
                 "prev/etc.) are authoring metadata. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/links/stylesheet/quirk-origin-check.html",
             "assertion": "stylesheet link handling"},
            {"suite": "wpt", "path": "html/semantics/document-metadata/the-link-element/link-load-event.html",
             "assertion": "link load/error event processing"},
        ],
    },
    "html5.4.9": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Chapter-level entry; decomposed to "
                 "html5.4.9.1-4.9.12 (including the new 4.9.11/4.9.12 entries). Recorded as "
                 "the mapped justification for its empty test list.",
    },
    "html5.4.9.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligations: (1) HTMLTableElement "
                 "interface (caption/tHead/tFoot/tBodies/rows, createCaption/deleteCaption/"
                 "createTBody/insertRow/deleteRow/createTFoot/deleteTFoot/createTHead/"
                 "deleteTHead) — mapped: html/semantics/tabular-data/the-table-element/ "
                 "(caption-methods.html, createTBody.html, insertRow-method-01.html, "
                 "tBodies.html, table-rows.html); (2) the table model formation is "
                 "html5.4.9.12; (3) the layout side is html5.10.3.9. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/tabular-data/the-table-element/table-rows.html",
             "assertion": "rows collection semantics"},
            {"suite": "wpt", "path": "html/semantics/tabular-data/the-table-element/insertRow-method-01.html",
             "assertion": "insertRow position semantics"},
            {"suite": "wpt", "path": "html/semantics/tabular-data/the-table-element/createTBody.html",
             "assertion": "createTBody semantics"},
        ],
    },
    "html5.4.9.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: HTMLTableSectionElement "
                 "interface — mapped: html/semantics/tabular-data/the-tbody-element/ (3 "
                 "cases). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/tabular-data/the-tbody-element/insertRow.html",
             "assertion": "tbody insertRow semantics"},
        ],
    },
    "html5.4.9.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: HTMLTableRowElement "
                 "interface (rowIndex/sectionRowIndex/cells/insertCell/deleteCell) — mapped: "
                 "html/semantics/tabular-data/the-tr-element/ (5 cases). Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/tabular-data/the-tr-element/insertCell.html",
             "assertion": "tr insertCell semantics"},
        ],
    },
    "html5.4.7.10": {
        "clause": "4.7.10",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/embedded-content-0.html#media-elements",
        "title": "Media elements",
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch; new requirement keyed to the section). "
                 "Obligations: (1) the resource selection algorithm and network state machine "
                 "— mapped: html/semantics/embedded-content/media-elements/loading-the-media-"
                 "resource/ (resource-selection-* and load-events-networkState.html); (2) "
                 "ready states and the load/event sequence — mapped: media-elements/"
                 "readyState_during_*.html; (3) playback (play/pause/loop/autoplay, seek/"
                 "timeupdate/ended) — mapped: media-elements/audio_loop_seek_to_eos.html and "
                 "the event families; (4) HTMLMediaElement interface (src/currentSrc/"
                 "networkState/buffered/currentTime/duration/volume/muted/error) — mapped: "
                 "media-elements/error-codes/error.html, audio_volume_check.html; (5) "
                 "MediaController/mediagroup, audio/video track lists, TimeRanges and "
                 "in-band tracks — named reasons recorded (no vendored 2014 cases; the "
                 "media-2014-semantics package owns the cluster). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/media-elements/loading-the-media-resource/resource-selection-currentSrc.html",
             "assertion": "Resource selection and currentSrc"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/media-elements/loading-the-media-resource/load-events-networkState.html",
             "assertion": "networkState transitions and load events"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/media-elements/readyState_during_canplay.html",
             "assertion": "ready states during canplay"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/media-elements/error-codes/error.html",
             "assertion": "MediaError codes"},
        ],
        "implementationAreas": ["Lite/Media", "Lite/Scripting/Dom/JsElement.cs"],
    },
    "html5.4.7.13": {
        "clause": "4.7.13",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/embedded-content-0.html#image-maps",
        "title": "Image maps",
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch; new requirement keyed to the section). "
                 "Obligations: (1) usemap resolution (hash-name reference, compatibility "
                 "caseless) — mapped: html/semantics/embedded-content/image-maps/"
                 "image-map-processing-model/hash-name-reference.html and usemap-casing cases "
                 "(the-img-element/usemap-casing.html); (2) area geometry/hit-testing and "
                 "dynamic re-resolution — mapped: hash-name-reference-dynamic.html and "
                 "-id-update.html; the pointer hit-testing route is the interaction route "
                 "(SS10.4.4 carries the rendering side). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/embedded-content/image-maps/image-map-processing-model/hash-name-reference.html",
             "assertion": "Image map resolution"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/image-maps/image-map-processing-model/hash-name-reference-dynamic.html",
             "assertion": "Dynamic map changes re-resolve"},
            {"suite": "wpt", "path": "html/semantics/embedded-content/the-img-element/usemap-casing.html",
             "assertion": "usemap name matching is compatibility caseless"},
        ],
        "implementationAreas": ["Lite/Interaction", "Lite/Scripting/Dom/JsElement.cs"],
    },
    "html5.4.7.14": {
        "clause": "4.7.14",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/embedded-content-0.html#mathml",
        "title": "MathML",
        "notes": "Reviewed 2026-11-18 (H10 SS4.7 batch; new requirement keyed to the section). "
                 "Obligations: (1) MathML parses in foreign content with the annotation-xml/"
                 "integration points — mapped: parse corpus html/syntax/parsing/resources/"
                 "math.dat (the M2 corpus work); (2) the MathML DOM/rendering obligations are "
                 "the MathML dependency's — mapped as the dependency per clause. Status stays "
                 "untested.",
    },
    "html5.4.9.11": {
        "clause": "4.9.11",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/tabular-data.html#attributes-common-to-td-and-th-elements",
        "title": "Attributes common to td and th elements",
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch; new requirement keyed to the section). "
                 "Obligations: (1) colspan/rowspan parsing with the span caps — mapped: html/"
                 "semantics/tabular-data/processing-model-1/span-limits.html and col-span-"
                 "limits.html; (2) rowspan 0 spans to the end of the section — mapped: "
                 "rowspan-0.html and rowspan-0-quirks.html; (3) headers attribute resolution "
                 "— mapped: named reason 'no dedicated vendored headers-resolution case; "
                 "recorded'. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/tabular-data/processing-model-1/span-limits.html",
             "assertion": "Span caps"},
            {"suite": "wpt", "path": "html/semantics/tabular-data/processing-model-1/rowspan-0.html",
             "assertion": "rowspan 0 semantics"},
        ],
        "implementationAreas": ["Lite/Scripting/Dom/JsElement.cs", "Lite/Layout"],
    },
    "html5.4.9.12": {
        "clause": "4.9.12",
        "url": "https://www.w3.org/TR/2014/REC-html5-20141028/tabular-data.html#processing-model-1",
        "title": "Processing model",
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch; new requirement keyed to the section). "
                 "Obligations: (1) forming a table (the slot/colspan/rowspan algorithm with "
                 "the caps) — mapped: html/semantics/tabular-data/processing-model-1/ (4 "
                 "cases); (2) forming the data-cell/header-cell relationships (headers "
                 "attribute) — mapped: named reason 'no dedicated vendored case; recorded'; "
                 "(3) the table layout itself is SS10.3.9 carried by the css21 track's table "
                 "obligations. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/tabular-data/processing-model-1/span-limits.html",
             "assertion": "Forming a table honours the span caps"},
        ],
        "implementationAreas": ["Lite/Layout"],
    },
    "html5.4.9.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: HTMLTableCaptionElement "
                 "— mapped: html/semantics/tabular-data/the-caption-element/ (1 case). Status "
                 "stays untested.",
    },
    "html5.4.9.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: HTMLTableColElement "
                 "interface (span reflection) — mapped: named reason 'no dedicated colgroup "
                 "interface case vendored; the col span parsing is covered at html5.4.9.4 "
                 "and the rendering at html5.10.3.9'. Status stays untested.",
    },
    "html5.4.9.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: the col element's span "
                 "attribute (non-negative integer > 0) — mapped: html/semantics/tabular-data/"
                 "processing-model-1/col-span-limits.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/tabular-data/processing-model-1/col-span-limits.html",
             "assertion": "col span parsing and limits"},
        ],
    },
    "html5.4.9.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: thead interface "
                 "semantics — mapped: html/semantics/tabular-data/the-thead-element/ (1 "
                 "case). Status stays untested.",
    },
    "html5.4.9.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: tfoot interface "
                 "semantics — mapped: html/semantics/tabular-data/the-tfoot-element/ (1 "
                 "case). Status stays untested.",
    },
    "html5.4.9.9": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: HTMLTableCellElement on "
                 "td — mapped: html/semantics/tabular-data/attributes-common-to-td-and-th-"
                 "elements/cellIndex.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/tabular-data/attributes-common-to-td-and-th-elements/cellIndex.html",
             "assertion": "cellIndex semantics"},
        ],
    },
    "html5.4.9.10": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.9 batch). Obligation: th element (scope/abbr/"
                 "headers reflection, header-cell role) — mapped: named reason 'scope/abbr "
                 "reflection has no dedicated vendored case; recorded'. Status stays "
                 "untested.",
    },
})


# ---------------------------------------------------------------------------
# Batch 7 — chapter 4.1-4.4 (root, metadata, sections, grouping), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "4.1": ("informative", "Structural introduction (the root element).", []),
    "4.1.1": ("user-agent",
              "Obligations: (1) the html element is the document's root element; (2) the "
              "lang/xml:lang global attributes carry the document's default language; "
              "(3) HTMLHtmlElement interface (the obsolete version member per SS11.3.4).",
              ["html5.4.1.1"]),
    "4.2": ("informative", "Structural introduction (document metadata).", []),
    "4.2.1": ("author", "The head element's content model (metadata content; the title "
              "requirement is authoring); the parser's in-head handling is SS8.2.5.4.4.", []),
    "4.2.2": ("user-agent",
              "Obligations: (1) the title element's text is the concatenation of its child "
              "Text nodes' data (markup inside is not text); (2) document.title per "
              "SS3.1.3 — mapped: html/semantics/document-metadata/the-title-element/"
              "title.text-01.html and title-multiple-elements.html; (3) RCDATA parsing "
              "(SS8.2.5.2) — mapped by the parse corpus's title cases.",
              ["html5.4.2.2"]),
    "4.2.3": ("user-agent",
              "Obligations: (1) base contributes the document base URL (first base with "
              "href in tree order, frozen per SS2.5.1) — mapped: html/semantics/"
              "document-metadata/the-base-element/base_multiple.html, base_href_specified."
              "html, base_srcdoc.html; (2) base's target attribute sets the default browsing "
              "context for hyperlinks and form submission — mapped: base_target_does_not_"
              "affect_iframe_src_navigation.html; (3) invalid/empty href handling — mapped: "
              "base_href_invalid.html, base_href_empty.html.", ["html5.4.2.3"]),
    "4.2.4": ("user-agent",
              "Obligations: (1) the link element's resource metadata processing model — "
              "fetching and applying stylesheets, load/error events, the relList (DOMTokenList "
              "per rel), hreflang/type/sizes/media reflection — mapped: html/semantics/"
              "document-metadata/the-link-element/link-load-event.html, link-load-error-"
              "events.html; (2) the link-type obligations are SS4.8.4 (icon/stylesheet/"
              "alternate processing) — mapped at html5.4.8.", ["html5.4.2.4"]),
    "4.2.5": ("user-agent",
              "Obligations: (1) meta charset/http-equiv processing — the encoding declaration "
              "(SS4.2.5.5/8.2.2.2) and pragma directives (SS4.2.5.3); (2) name/content "
              "reflection; (3) the meta element parsing model (SS8.2.5.4.4) — mapped: html/"
              "semantics/document-metadata/the-meta-element/ (21 cases).", ["html5.4.2.5"]),
    "4.2.5.1": ("author", "Standard metadata names (authoring table).", []),
    "4.2.5.2": ("author", "Other metadata names (extension rules for pragmas).", []),
    "4.2.5.3": ("user-agent",
                "Obligations: (1) the pragma directive processing — charset (encoding "
                "declaration; must occur within the first 1024 bytes for the prescan), "
                "default-style (selecting the preferred stylesheet set), content-language, "
                "and http-equiv=refresh (the refresher: the UA navigates to the specified URL "
                "after the delay with the documented clamping) — mapped: html/semantics/"
                "document-metadata/the-meta-element/ (charset and pragma cases); refresh "
                "navigation named reason 'navigation-side; exercised by the navigation "
                "family'.", ["html5.4.2.5"]),
    "4.2.5.4": ("author", "Other pragma directives (authoring rules).", []),
    "4.2.5.5": ("user-agent",
                "Obligations: (1) the character encoding declaration — the charset state "
                "feeds SS8.2.2.2's encoding determination (prescan and restart) — mapped: "
                "unit Lite.Tests/EncodingSnifferTests.cs#MetaHttpEquivalent_PrescanExtractsCharsetFromContent "
                "and the-meta-element/ charset cases.", ["html5.4.2.5"]),
    "4.2.6": ("user-agent",
              "Obligations: (1) the style element's processing — the element's children are a "
              "CSS sheet applied to the document (media attribute, type attribute, "
              "blocking/inline handling, scoped per the 2014 letter) — mapped: html/semantics/"
              "document-metadata/the-style-element/ (29 cases); the CSS cascade itself is "
              "the css21 dependency.", ["html5.4.2.6"]),
    "4.2.7": ("informative",
              "Styling: the styling processing model recap; obligations carried at SS4.2.6 "
              "and the CSS dependency.", []),
    "4.3": ("informative", "Structural introduction (sections).", []),
    "4.3.1": ("user-agent",
              "Obligations: (1) HTMLBodyElement interface (bgColor/link/vLink/aLink/text "
              "obsolete reflection per SS11.3.4/SS10.3.1 presentational hints; onafterprint/"
              "onbeforeprint/ononline/onoffline/onbeforeunload/onunload/onhashchange/"
              "onpopstate/onresize event handlers via WindowEventHandlers on body) — mapped: "
              "unit Lite.Tests/DocumentColorTests.cs and the event-handler work; (2) body as "
              "the default event-handler target (body mirrors window handlers) — mapped: "
              "html/browsers/ event handler cases.", ["html5.4.3.1"]),
    "4.3.2": ("author", "article element semantics (independent, self-contained content).", []),
    "4.3.3": ("author", "section element semantics (generic document section).", []),
    "4.3.4": ("author", "nav element semantics (navigation links).", []),
    "4.3.5": ("author", "aside element semantics (tangentially related content).", []),
    "4.3.6": ("author", "h1-h6 semantics (headings, ranking); rendering per SS10.3.7.", []),
    "4.3.7": ("author", "header element semantics (introductory content).", []),
    "4.3.8": ("author", "footer element semantics (footer for its nearest ancestor "
              "sectioning content).", []),
    "4.3.9": ("author", "address element semantics (contact information).", []),
    "4.3.10": ("author", "Headings and sections (the document outline authoring rules).", []),
    "4.3.10.1": ("author", "Creating an outline (the outline algorithm as authoring "
                 "material; no UA-exposed API exists).", []),
    "4.3.10.2": ("informative", "Sample outlines (non-normative examples).", []),
    "4.3.11": ("informative", "Usage summary table (authoring).", []),
    "4.3.11.1": ("informative", "Article or section? (authoring guidance).", []),
    "4.4": ("informative", "Structural introduction (grouping content).", []),
    "4.4.1": ("author", "p element semantics (paragraph); the paragraph definition is "
              "SS3.2.4.3; the parser's p-implied end tags are SS8.2.5.4.7.", []),
    "4.4.2": ("author", "hr element semantics (thematic break); rendering per SS10.3.12 "
              "(html5.10.3.12).", []),
    "4.4.3": ("author", "pre element semantics (preformatted text; the leading-newline "
              "authoring rule; rendering per SS10.3.4).", []),
    "4.4.4": ("mixed", "Obligations: (1) the blockquote element's cite attribute is a URL "
              "(author constraint; UA-side re-resolution per SS2.5.3); (2) HTMLQuoteElement "
              "interface (cite reflection) — carried at html5.3.2's reflection inventory.",
              ["html5.4.4.4"]),
    "4.4.5": ("user-agent",
              "Obligations: (1) HTMLOListElement interface (reversed/start/type reflection "
              "with start parsed per SS2.4.4.1) — mapped: html/semantics/grouping-content/"
              "the-ol-element/ol.start-reflection-1.html; (2) list numbering semantics "
              "(start/reversed/type feeding the item numbering) — mapped: grouping-ol.html "
              "and the reftests (rendering side SS10.3.8).", ["html5.4.4.5"]),
    "4.4.6": ("author", "ul element semantics (unordered list).", []),
    "4.4.7": ("user-agent",
              "Obligations: (1) HTMLLIElement interface (value reflection parsed per "
              "SS2.4.4.1) — mapped: html/semantics/grouping-content/the-li-element/ "
              "(18 cases incl. the value reflection); (2) list item numbering semantics — "
              "mapped via the reftests (rendering side SS10.3.8).", ["html5.4.4.7"]),
    "4.4.8": ("author", "dl element semantics (description list).", []),
    "4.4.9": ("author", "dt element semantics (term).", []),
    "4.4.10": ("author", "dd element semantics (description).", []),
    "4.4.11": ("author", "figure element semantics (self-contained flow content).", []),
    "4.4.12": ("author", "figcaption element semantics (figure caption).", []),
    "4.4.13": ("author", "div element semantics (generic container).", []),
    "4.4.14": ("author", "main element semantics (dominant content; must not be nested "
               "within another main).", []),
})

REQUIREMENTS.update({
    "html5.4.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.1 batch). Chapter-level entry; decomposed to "
                 "html5.4.1.1. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.1.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.1 batch). Obligations: (1) html is the root "
                 "element — mapped: the parse corpus (html/syntax/parsing/resources/tests1.dat "
                 "asserts the root html element) and dom/nodes/Document-createElement.html; "
                 "(2) HTMLHtmlElement interface — named reason 'no dedicated vendored case; "
                 "interface carried by the engine's element bootstrap'. Status stays "
                 "untested.",
    },
    "html5.4.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.2 batch). Chapter-level entry; decomposed to "
                 "html5.4.2.1-4.2.6. Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.4.2.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.2 batch). Section 4.2.1's content model is "
                 "authoring; the parser's in-head handling is SS8.2.5.4.4 (mapped by the "
                 "parse corpus). Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.4.2.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.2 batch). Obligations: (1) the title element's "
                 "text model — mapped: html/semantics/document-metadata/the-title-element/"
                 "title.text-01.html and title-multiple-elements.html; (2) document.title "
                 "(SS3.1.3) — mapped at html5.3.1; (3) RCDATA parsing — mapped by the parse "
                 "corpus. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/document-metadata/the-title-element/title.text-01.html",
             "assertion": "title text model"},
            {"suite": "wpt", "path": "html/semantics/document-metadata/the-title-element/title-multiple-elements.html",
             "assertion": "first title element in tree order wins"},
        ],
    },
    "html5.4.2.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.2 batch). Obligations: (1) base contributes "
                 "the document base URL — mapped: html/semantics/document-metadata/"
                 "the-base-element/base_multiple.html, base_href_specified.html, base_srcdoc."
                 "html; (2) base target default browsing context — mapped: base_target_does_"
                 "not_affect_iframe_src_navigation.html; (3) invalid/empty href — mapped: "
                 "base_href_invalid.html, base_href_empty.html. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/document-metadata/the-base-element/base_multiple.html",
             "assertion": "First base with href wins"},
            {"suite": "wpt", "path": "html/semantics/document-metadata/the-base-element/base_srcdoc.html",
             "assertion": "srcdoc documents ignore base"},
        ],
    },
    "html5.4.2.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.2 batch). Obligations: (1) the link element's "
                 "resource metadata processing model (fetch, load/error events, relList) — "
                 "mapped: html/semantics/document-metadata/the-link-element/link-load-event."
                 "html, link-load-error-events.html, document-without-browsing-context.html; "
                 "(2) link-type processing (icon/stylesheet/alternate) — mapped at "
                 "html5.4.8. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/document-metadata/the-link-element/link-load-event.html",
             "assertion": "link load event processing"},
            {"suite": "wpt", "path": "html/semantics/document-metadata/the-link-element/link-load-error-events.html",
             "assertion": "link error event processing"},
        ],
    },
    "html5.4.2.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.2 batch). Obligations: (1) the encoding "
                 "declaration (charset state; prescan/restart per SS8.2.2.2) — mapped: unit "
                 "Lite.Tests/EncodingSnifferTests.cs#MetaHttpEquivalent_PrescanExtractsCharsetFromContent "
                 "and html/semantics/document-metadata/the-meta-element/ charset cases; "
                 "(2) pragma directives (default-style, content-language, refresh) — mapped: "
                 "the-meta-element/ pragma cases; refresh navigation recorded with the "
                 "navigation family; (3) name/content reflection — mapped: the-meta-element/ "
                 "reflection cases. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/EncodingSnifferTests.cs#MetaHttpEquivalent_PrescanExtractsCharsetFromContent",
             "assertion": "The encoding declaration drives the prescan"},
        ],
    },
    "html5.4.2.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.2 batch). Obligation: the style element's "
                 "processing (apply its content as a sheet; media/type attributes) — mapped: "
                 "html/semantics/document-metadata/the-style-element/ (29 cases) and html/"
                 "semantics/document-metadata/interactions-of-styling-and-scripting/; the "
                 "CSS cascade is the css21 dependency. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/document-metadata/the-style-element/style_media.html",
             "assertion": "style element media attribute processing"},
        ],
    },
    "html5.4.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Chapter-level entry; decomposed to "
                 "html5.4.3.1-4.3.9. Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.4.3.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Obligations: (1) HTMLBodyElement "
                 "obsolete presentational reflection (bgColor/link/vLink/aLink/text) — "
                 "mapped: unit Lite.Tests/DocumentColorTests.cs; (2) body's window event "
                 "handler mirroring — mapped: the on* reflection work (Lite.Tests/EventsTests."
                 "cs) and html/browsers/ event handler cases. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/DocumentColorTests.cs#DocumentColor_BodyAttributeChangeRepaints",
             "assertion": "body presentational attributes track changes"},
        ],
    },
    "html5.4.3.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Section 4.3.2 (article) is element "
                 "semantics — authoring; no user-agent obligation beyond the HTMLElement "
                 "surface. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.3.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Element semantics (section) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.3.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Element semantics (nav) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.3.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Element semantics (aside) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.3.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Element semantics (header) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.3.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Element semantics (footer) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.3.9": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.3 batch). Element semantics (address) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Chapter-level entry; decomposed to "
                 "html5.4.4.1-4.4.14. Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.4.4.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Section 4.4.1 (p) is element "
                 "semantics — authoring; the parser handling is SS8.2.5.4.7 (parse corpus). "
                 "Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Section 4.4.2 (hr) — authoring "
                 "semantics; rendering mapped at html5.10.3.12. Recorded as the mapped "
                 "justification for its empty test list.",
    },
    "html5.4.4.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Section 4.4.3 (pre) — authoring; "
                 "the parser's preserved-newline handling is SS8.2.5.2 (parse corpus). "
                 "Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Obligation: blockquote's cite "
                 "attribute and HTMLQuoteElement — mapped: named reason 'no dedicated "
                 "vendored blockquote case; cite reflection carried at html5.3.2's "
                 "reflection inventory'. Status stays untested.",
    },
    "html5.4.4.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Obligations: (1) HTMLOListElement "
                 "reflection — mapped: html/semantics/grouping-content/the-ol-element/ol."
                 "start-reflection-1.html and ol.start-reflection-2.html; (2) numbering "
                 "semantics — mapped: grouping-ol.html and the start/type/reversed reftests "
                 "(rendering side at html5.10.3.8). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/grouping-content/the-ol-element/ol.start-reflection-1.html",
             "assertion": "ol start reflection"},
            {"suite": "wpt", "path": "html/semantics/grouping-content/the-ol-element/grouping-ol.html",
             "assertion": "ol list numbering"},
        ],
    },
    "html5.4.4.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Obligations: (1) HTMLLIElement value "
                 "reflection — mapped: html/semantics/grouping-content/the-li-element/ "
                 "(value cases); (2) numbering semantics — mapped via the reftests "
                 "(rendering side at html5.10.3.8). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/grouping-content/the-li-element/grouping-li-reftest-001.html",
             "assertion": "li numbering"},
        ],
    },
    "html5.4.4.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Element semantics (dl) — authoring. "
                 "Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4.9": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Element semantics (dt) — authoring. "
                 "Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4.10": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Element semantics (dd) — authoring. "
                 "Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4.11": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Element semantics (figure) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4.12": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Element semantics (figcaption) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4.13": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Element semantics (div) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
    "html5.4.4.14": {
        "notes": "Reviewed 2026-11-18 (H10 SS4.4 batch). Element semantics (main) — "
                 "authoring. Recorded as the mapped justification for its empty test list.",
    },
})


# ---------------------------------------------------------------------------
# Batch 8 — chapter 5 (Loading Web pages), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "5": ("informative", "Structural introduction to Loading Web pages; the obligations are "
          "SS5.1-5.7 (mapped to the chapter-level html5.5.x requirements).", []),
    "5.1": ("user-agent",
            "Obligations: (1) the browsing context model — a browsing context's active "
            "document, its Window, the related browsing contexts, the view, the session "
            "history; (2) creation of browsing contexts (iframe/embed/object/nested; "
            "window.open); (3) the events-fire rules on the active document.",
            ["html5.5.1"]),
    "5.1.1": ("user-agent",
              "Obligations: (1) nested browsing contexts — an iframe/embed/object creates a "
              "nested context with its own Document; (2) the iframe element's nested context "
              "creation and load — mapped: html/semantics/embedded-content/the-iframe-element/ "
              "(164 cases); (3) contentDocument same-origin gate — mapped: document-getters-"
              "return-null-for-cross-origin.html.", ["html5.5.1"]),
    "5.1.1.1": ("user-agent", "Obligations: navigating nested browsing contexts in the DOM — "
                "the frameElement/parent/top chain and the window's proxy identity — mapped: "
                "html/browsers/the-window-object/window-aliases.html and window-properties."
                "https.html.", ["html5.5.1"]),
    "5.1.2": ("user-agent",
              "Obligations: auxiliary browsing contexts — window.open creates an auxiliary "
              "context with the opener relationship — mapped: html/browsers/the-window-object/"
              "open-close/ (30 cases) and window-open-popup-behavior.html.",
              ["html5.5.1"]),
    "5.1.2.1": ("user-agent", "Obligations: navigating auxiliary browsing contexts in the DOM "
                "— opener/WindowProxy semantics — mapped: html/browsers/the-window-object/"
                "open-close/ and noopener-noreferrer-BarProp.window.js.", ["html5.5.1"]),
    "5.1.3": ("user-agent", "Obligations: secondary browsing contexts — a context opened with "
              "noopener has no opener — mapped: html/browsers/the-window-object/"
              "window-open-noopener.html and window-open-noreferrer.html.", ["html5.5.1"]),
    "5.1.4": ("user-agent",
              "Obligations: the security model of browsing contexts — cross-origin access to "
              "Window/Location members is restricted to the defined safe list, and "
              "document.domain relaxation applies — mapped: html/browsers/the-window-object/"
              "security-window.html and html/browsers/origin/.", ["html5.5.1"]),
    "5.1.5": ("user-agent", "Obligations: groupings of browsing contexts (the 2014 "
              "top-level/auxiliary grouping rules for script access) — mapped: named reason "
              "'2014 grouping semantics; the modern COOP/COEP cases are post-target; "
              "recorded'.", ["html5.5.1"]),
    "5.1.6": ("user-agent", "Obligations: browsing context names (the name rules, invalid "
              "names starting with '_', the name<->WindowProxy lookup) — mapped: html/"
              "browsers/windows/browsing-context-names/ (16 cases).", ["html5.5.1"]),
    "5.2": ("user-agent",
            "Obligations: (1) the Window object — the global scope proxy, the window "
            "property, document/defaultView identity, stop(), close(), closed, "
            "window.frames/self/parent/top/length/opener; (2) the WindowProxy exotic object "
            "(SS5.2.8); (3) the user interface elements (SS5.2.7) are the browser-chrome "
            "boundary (html5.profile.browser-chrome) — mapped: html/browsers/the-window-"
            "object/ (82 cases) and window-aliases.html, self-et-al.window.js.",
            ["html5.5.2"]),
    "5.2.1": ("user-agent",
              "Obligations: security of the Window object — cross-origin Window and "
              "Location expose only the safe members (closed/frames/length/location/"
              "opener/parent/self/top/window/postMessage/close/focus/blur) — mapped: html/"
              "browsers/origin/cross-origin-objects/ (8 cases) and the-window-object/"
              "security-window.html.", ["html5.5.2"]),
    "5.2.2": ("user-agent",
              "Obligations: window.open — the browsing-context creation/navigating-by-name "
              "API (URL parsing, name, features, noopener, the popup behaviours) — mapped: "
              "html/browsers/the-window-object/window-open-invalid-url.html, "
              "window-open-defaults.window.js, window-open-popup-behavior.html; the "
              "published engine gap: window.open does not exist (M1 static review) — the "
              "Milestone 4 navigator/window packages own it.", ["html5.5.2"]),
    "5.2.3": ("user-agent",
              "Obligations: accessing other browsing contexts — frames/self/parent/top, the "
              "length attribute and indexed access, the document-attribute identity — "
              "mapped: html/browsers/the-window-object/window-indexed-properties.html, "
              "window-indexed-properties-strict.html, length-attribute.window.js, "
              "window-aliases.html.", ["html5.5.2"]),
    "5.2.4": ("user-agent",
              "Obligations: named access on the Window object — the supported property names "
              "rules (name/id of embed/form/iframe/img/object) and shadowing rules — mapped: "
              "html/browsers/the-window-object/named-access-on-the-window-object/ (16 cases).",
              ["html5.5.2"]),
    "5.2.5": ("user-agent", "Obligations: GC and browsing contexts — a user agent must not "
              "collect a browsing context whose Window is reachable (opener/frames) — "
              "mapped: html/browsers/the-window-object/garbage-collection-and-browsing-"
              "contexts/ (6 cases).", ["html5.5.2"]),
    "5.2.6": ("user-agent", "Obligations: closing browsing contexts — close() only scripts-"
              "opened contexts, closed attribute, the closing steps — mapped: html/browsers/"
              "the-window-object/close-method.window.js and closed-attribute.window.js.",
              ["html5.5.2"]),
    "5.2.7": ("profile-excluded",
              "BarProp and the browser interface elements (menubar/toolbar/locationbar/"
              "personalbar/scrollbars/statusbar) are browser chrome — the published profile "
              "boundary (html5.profile.browser-chrome); the historical window.status/"
              "defaultstatus members are non-normative residue.", ["html5.profile.browser-chrome"]),
    "5.2.8": ("user-agent",
              "Obligations: the WindowProxy exotic object — [[GetPrototypeOf]]/[[DefineOwn"
              "Property]]/prototype-setting behaviours, same-origin vs cross-origin "
              "distinctions, identity across navigations — mapped: html/browsers/"
              "the-windowproxy-exotic-object/ (8 cases).", ["html5.5.2"]),
    "5.3": ("user-agent",
            "Obligations: the origin model — scheme/host/port tuples, opaque origins, the "
            "origin of a Document/URL, and the origin-checking hooks — mapped: html/browsers/"
            "origin/ (api 14 cases) and the origins-and-sandbox package's regressions.",
            ["html5.5.3"]),
    "5.3.1": ("user-agent",
              "Obligations: relaxing the same-origin restriction — document.domain's "
              "getter/setter semantics (the sandbox and opaque-origin gates) — mapped: html/"
              "browsers/origin/relaxing-the-same-origin-restriction/ (5 cases); the "
              "sandbox package records the SecurityError path.", ["html5.5.3"]),
    "5.4": ("user-agent",
            "Obligations: the sandboxing model — the iframe sandbox attribute parses the "
            "token set (allow-forms, allow-pointer-lock, allow-popups, allow-same-origin, "
            "allow-scripts, allow-top-navigation), flags inherit into nested contexts, and "
            "each flag gates the listed behaviours (script execution, same-origin, forms, "
            "popups, top navigation) — mapped: html/browsers/sandboxing/ (the 20-case "
            "family) and unit Lite.Tests/SandboxTests.cs (8 tests from the origins-and-"
            "sandbox package).", ["html5.5.4"]),
    "5.5": ("user-agent",
            "Obligations: the session history model — the joint session history, entries "
            "(same-document/cross-document), the current entry, and traversal — mapped: "
            "html/browsers/history/the-session-history-of-browsing-contexts/ and "
            "html/browsers/history/joint-session-history/; the history-and-navigation "
            "package's regressions (Lite.Tests/HistoryTests.cs) pin the shared session "
            "history.", ["html5.5.5"]),
    "5.5.1": ("user-agent",
              "Obligations: the session history of browsing contexts — entry kinds, the "
              "document state object, traversal state (the restored-document rules) — "
              "mapped: html/browsers/history/the-session-history-of-browsing-contexts/ "
              "(1 case) and the history-and-navigation package's HistoryTests.", ["html5.5.5"]),
    "5.5.2": ("user-agent",
              "Obligations: the History interface — length/state/go/back/forward/"
              "pushState/replaceState (the same-document entry creation, popstate firing, "
              "the state serialization per SS2.7.5) — mapped: html/browsers/history/"
              "the-history-interface/ (74 cases) and unit Lite.Tests/HistoryTests.cs.",
              ["html5.5.5"]),
    "5.5.3": ("user-agent",
              "Obligations: the Location interface — href/assign/replace/reload, the URL "
              "reflection, the [OverrideBuiltins] named access removal, and the "
              "document-identity rules — mapped: html/browsers/history/the-location-interface/ "
              "(67 cases).", ["html5.5.5"]),
    "5.5.3.1": ("user-agent",
                "Obligations: security of the Location interface — cross-origin access "
                "restricted to href/replace — mapped: html/browsers/history/the-location-"
                "interface/ security cases and html/browsers/origin/cross-origin-objects/.",
                ["html5.5.5"]),
    "5.5.4": ("informative", "Implementation notes for session history "
              "(non-normative implementation guidance).", []),
    "5.6": ("informative", "Structural introduction to Browsing the Web.", []),
    "5.6.1": ("user-agent",
              "Obligations: navigating across documents — the navigate algorithm "
              "(early aborts, the about:blank/srcdoc handling, redirect handling, the load "
              "event, the browsing context's document replacement, the hash-only navigation "
              "path) — mapped: html/browsers/browsing-the-web/navigating-across-documents/ "
              "(133 cases); the history-and-navigation package owns the measured cluster.",
              ["html5.5.6"]),
    "5.6.2": ("user-agent",
              "Obligations: page load processing model for HTML files — parse per SS8.2, "
              "deferred scripts before load, the load event, and the encoding decision — "
              "mapped: html/browsers/browsing-the-web/navigating-across-documents/ "
              "(load-event and encoding cases).", ["html5.5.6"]),
    "5.6.3": ("user-agent", "Obligations: page load processing model for XML files — parse "
              "as XML (an XML parse error renders the error page), load event — mapped: "
              "named reason 'XML load model; exercised by the XML document tests (XhtmlTests/"
              "DocumentContentType cases)'.", ["html5.5.6"]),
    "5.6.4": ("user-agent", "Obligations: page load processing model for text files — render "
              "the text with the UA stylesheet — mapped: html/browsers/browsing-the-web/"
              "read-text/ (1 case).", ["html5.5.6"]),
    "5.6.5": ("user-agent", "Obligations: multipart/x-mixed-replace processing — mapped: "
              "named reason 'no multipart viewer backend; recorded'.", ["html5.5.6"]),
    "5.6.6": ("user-agent", "Obligations: page load processing model for media — mapped: "
              "named reason 'media viewer; the media package records'.", ["html5.5.6"]),
    "5.6.7": ("user-agent", "Obligations: page load processing model for plugin content — "
              "named reason 'no plugin system; recorded gap'.", ["html5.5.6"]),
    "5.6.8": ("user-agent", "Obligations: inline content without a DOM (e.g. text/plain "
              "resources rendered via the viewer) — mapped: html/infrastructure/terminology/"
              "plugins/text-plain.html.", ["html5.5.6"]),
    "5.6.9": ("user-agent",
              "Obligations: navigating to a fragment identifier — the scroll-to-fragment "
              "steps, the :target semantics, and the same-document fragment navigation — "
              "mapped: html/browsers/browsing-the-web/scroll-to-fragid/ (23 cases).",
              ["html5.5.6"]),
    "5.6.10": ("user-agent",
               "Obligations: history traversal — the traversal algorithm (same-document vs "
               "cross-document entries, popstate/pageshow/hashchange firing, the pending "
               "traversal queue) — mapped: html/browsers/browsing-the-web/history-traversal/ "
               "(61 cases) and unit Lite.Tests/HistoryTests.cs.", ["html5.5.6"]),
    "5.6.10.1": ("user-agent", "Obligations: the popstate/pageshow/hashchange event "
                 "definitions — mapped: html/browsers/browsing-the-web/history-traversal/.",
                 ["html5.5.6"]),
    "5.6.11": ("user-agent",
               "Obligations: unloading documents — the unload steps (beforeunload prompt "
               "with the allow-unloaders rules, unload event, the pagehide ordering) — "
               "mapped: html/browsers/browsing-the-web/unloading-documents/ (32 cases).",
               ["html5.5.6"]),
    "5.6.11.1": ("user-agent", "Obligations: the pagehide event definition — mapped via the "
                 "unloading family.", ["html5.5.6"]),
    "5.6.12": ("user-agent", "Obligations: aborting a document load (the abort algorithm and "
               "the navigate re-entrancy rules) — mapped: named reason 'navigation-side; "
               "the navigate family records'.", ["html5.5.6"]),
    "5.7": ("user-agent",
            "Obligations: the offline web applications model — application caches, the "
            "cache manifest format and parsing, the download/update algorithm, the "
            "selection algorithm, the networking model changes, expiry, the API and browser "
            "state — mapped: html/browsers/offline/ (the family; the 8 manual-kind files "
            "classified by static review) — named reason 'no applicationCache implementation "
            "exists (M1 static review); the fixtures and implementation join the Milestone "
            "4/6 queue per the plan's published decision'.", ["html5.5.7"]),
    "5.7.1": ("informative", "Offline web applications introduction (tutorial).", []),
    "5.7.1.1": ("user-agent", "Obligations: supporting offline caching for legacy "
                "applications (the obsolete attribute handling) — mapped via the offline "
                "family.", ["html5.5.7"]),
    "5.7.1.2": ("informative", "Event summary for application caches (recap).", []),
    "5.7.2": ("user-agent", "Obligations: application caches (the cache group semantics, "
              "the ABSENT/etc status lifecycle) — mapped: html/browsers/offline/"
              "application-cache-api/ (5 cases).", ["html5.5.7"]),
    "5.7.3": ("user-agent", "Obligations: the cache manifest syntax — mapped: html/browsers/"
              "offline/introduction-4/ (5 cases).", ["html5.5.7"]),
    "5.7.3.1": ("informative", "Sample manifests (non-normative examples).", []),
    "5.7.3.2": ("author", "Writing cache manifests (authoring rules).", []),
    "5.7.3.3": ("user-agent", "Obligations: parsing cache manifests — mapped: the offline "
                "family's parsing cases.", ["html5.5.7"]),
    "5.7.4": ("user-agent", "Obligations: the download/update algorithm — mapped: the "
              "offline family; manual-evidence rows recorded.", ["html5.5.7"]),
    "5.7.5": ("user-agent", "Obligations: the application cache selection algorithm — "
              "mapped: the offline family.", ["html5.5.7"]),
    "5.7.6": ("user-agent", "Obligations: changes to the networking model — mapped: the "
              "offline family; the serving-side behaviour needs the wptserve route.",
              ["html5.5.7"]),
    "5.7.7": ("user-agent", "Obligations: expiring application caches — mapped: the offline "
              "family.", ["html5.5.7"]),
    "5.7.8": ("informative", "Disk space (implementation-defined; no testable obligation).", []),
    "5.7.9": ("user-agent", "Obligations: the application cache API (ApplicationCache "
              "interface) — mapped: html/browsers/offline/application-cache-api/ (5 cases).",
              ["html5.5.7"]),
    "5.7.10": ("user-agent", "Obligations: browser state (the online/offline events and "
               "navigator.onLine) — mapped: html/browsers/offline/browser-state/ (2 cases); "
               "the M1 static review recorded the fixed navigator.onLine gap.",
               ["html5.5.7"]),
})

REQUIREMENTS.update({
    "html5.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS5 batch). Chapter-level entry; decomposed to "
                 "html5.5.1-5.7. Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.5.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS5 batch, SS5.1-5.1.6). Obligations: (1) the "
                 "browsing context model and nested contexts — mapped: html/semantics/"
                 "embedded-content/the-iframe-element/ (164 cases) and document-getters-"
                 "return-null-for-cross-origin.html; (2) auxiliary/secondary contexts and "
                 "the opener model — mapped: html/browsers/the-window-object/open-close/ "
                 "(30 cases), window-open-noopener.html, window-open-noreferrer.html; "
                 "(3) browsing context names — mapped: html/browsers/windows/browsing-"
                 "context-names/ (16 cases); (4) the security model — mapped: html/browsers/"
                 "the-window-object/security-window.html; (5) 2014 groupings — named reason "
                 "'no 2014-specific vendored case; post-target COOP/COEP excluded'. Status "
                 "stays untested.",
        "tests": [
            {"suite": "wpt", "path": "lite/html5/iframe-initial-document.html",
             "assertion": "Nested browsing context creation with an initial document"},
            {"suite": "wpt", "path": "html/browsers/windows/browsing-context-names/choose-_blank-001.html",
             "assertion": "Browsing context name resolution"},
            {"suite": "wpt", "path": "html/browsers/the-window-object/window-open-noopener.html",
             "assertion": "noopener creates a secondary browsing context"},
        ],
    },
    "html5.5.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS5 batch, SS5.2-5.2.8). Obligations: (1) the "
                 "Window object surface — mapped: html/browsers/the-window-object/ (82 "
                 "cases): window-aliases.html, self-et-al.window.js, window-indexed-"
                 "properties.html, length-attribute.window.js, document-attribute.window.js; "
                 "(2) named access — mapped: named-access-on-the-window-object/ (16 cases); "
                 "(3) close/closed — mapped: close-method.window.js, closed-attribute."
                 "window.js; (4) GC retention — mapped: garbage-collection-and-browsing-"
                 "contexts/ (6 cases); (5) window.open — mapped: window-open-invalid-url.html "
                 "and window-open-popup-behavior.html (the engine gap: no window.open, M1 "
                 "static review, Milestone 4 queue); (6) WindowProxy exotic object — mapped: "
                 "html/browsers/the-windowproxy-exotic-object/ (8 cases); (7) cross-origin "
                 "security — mapped: html/browsers/origin/cross-origin-objects/ (8 cases); "
                 "(8) browser interface elements — profile-excluded "
                 "(html5.profile.browser-chrome). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/browsers/the-window-object/window-aliases.html",
             "assertion": "window/self/parent/top identity"},
            {"suite": "wpt", "path": "html/browsers/the-window-object/window-indexed-properties.html",
             "assertion": "Indexed access over frames"},
            {"suite": "wpt", "path": "html/browsers/the-window-object/named-access-on-the-window-object/named-objects.html",
             "assertion": "Named access on window"},
            {"suite": "wpt", "path": "html/browsers/the-windowproxy-exotic-object/windowproxy-define-own-property-unforgeable-same-origin.html",
             "assertion": "WindowProxy exotic behaviour"},
        ],
    },
    "html5.5.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS5 batch, SS5.3-5.3.1). Obligations: (1) the "
                 "origin model — mapped: html/browsers/origin/api/ (14 cases) and the "
                 "origins-and-sandbox package's regressions (unit Lite.Tests/SandboxTests.cs "
                 "opaque-origin cases); (2) document.domain relaxation — mapped: html/"
                 "browsers/origin/relaxing-the-same-origin-restriction/ (5 cases) and the "
                 "sandbox package's SecurityError case. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/SandboxTests.cs#Sandbox_WithoutSameOrigin_IsOpaqueToTheParent",
             "assertion": "Opaque origins read as null"},
        ],
    },
    "html5.5.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS5 batch). Obligations: the sandbox model (token "
                 "parsing, inheritance, per-flag gates) — mapped: html/browsers/sandboxing/ "
                 "(the 20-case family) and unit Lite.Tests/SandboxTests.cs (8 tests). Status "
                 "stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/SandboxTests.cs#Sandbox_FlagsInheritIntoNestedFrames",
             "assertion": "sandbox token parsing and inheritance"},
            {"suite": "wpt", "path": "html/browsers/sandboxing/sandbox-allow-scripts.html",
             "assertion": "allow-scripts gates execution"},
            {"suite": "wpt", "path": "html/browsers/sandboxing/sandbox-allow-same-origin.html",
             "assertion": "allow-same-origin gates the same-origin flag"},
        ],
    },
    "html5.5.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS5 batch, SS5.5-5.5.4). Obligations: (1) the "
                 "session history model — mapped: html/browsers/history/the-session-history-"
                 "of-browsing-contexts/ and unit Lite.Tests/HistoryTests.cs (5 tests: the "
                 "shared session history, traversal kinds, popstate); (2) the History "
                 "interface — mapped: html/browsers/history/the-history-interface/ (74 "
                 "cases); (3) the Location interface — mapped: html/browsers/history/"
                 "the-location-interface/ (67 cases); (4) Location security — mapped: "
                 "html/browsers/origin/cross-origin-objects/. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/HistoryTests.cs#History_CrossDocumentTraversalRequestsTheTargetUrl",
             "assertion": "Cross-document traversal reloads"},
            {"suite": "wpt", "path": "html/browsers/history/the-history-interface/001.html",
             "assertion": "History API surface"},
            {"suite": "wpt", "path": "html/browsers/history/the-location-interface/assign_after_load.html",
             "assertion": "Location assign"},
        ],
    },
    "html5.5.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS5 batch, SS5.6-5.6.12). Obligations: (1) the "
                 "navigate algorithm and load pipeline — mapped: html/browsers/browsing-the-"
                 "web/navigating-across-documents/ (133 cases; the history-and-navigation "
                 "package owns the measured cluster); (2) fragment navigation — mapped: "
                 "html/browsers/browsing-the-web/scroll-to-fragid/ (23 cases); (3) history "
                 "traversal and popstate/pageshow — mapped: html/browsers/browsing-the-web/"
                 "history-traversal/ (61 cases); (4) unloading documents — mapped: html/"
                 "browsers/browsing-the-web/unloading-documents/ (32 cases); (5) the "
                 "text/plain load model — mapped: html/browsers/browsing-the-web/read-text/; "
                 "(6) XML/multipart/media/plugin load models — named reasons recorded (XML "
                 "via the XML document tests; multipart/plugin have no backend; recorded "
                 "gaps); (7) aborting a document load — named reason 'navigation-side; "
                 "recorded'. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/browsers/browsing-the-web/scroll-to-fragid/001.html",
             "assertion": "Fragment navigation scrolling"},
            {"suite": "wpt", "path": "html/browsers/browsing-the-web/history-traversal/browsing_context_name.html",
             "assertion": "popstate during traversal"},
            {"suite": "wpt", "path": "html/browsers/browsing-the-web/unloading-documents/beforeunload-canceling.html",
             "assertion": "beforeunload cancellation"},
        ],
    },
    "html5.5.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS5 batch, SS5.7-5.7.10). Obligations: the "
                 "offline web applications model (application caches, manifest parsing, the "
                 "download/update algorithm, cache selection, networking changes, expiry, "
                 "the ApplicationCache API, browser state) — mapped: html/browsers/offline/ "
                 "(the family; the 8 manual-kind files are static reviewed) — named reason "
                 "'no applicationCache implementation exists (M1 static review); fixtures "
                 "and implementation join the Milestone 4/6 queue per the plan's published "
                 "decision'. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/browsers/offline/application-cache-api/api_status_checking-manual.html",
             "assertion": "ApplicationCache status checking (manual-evidence row)"},
        ],
    },
})


# ---------------------------------------------------------------------------
# Batch 9 — chapter 6 (Web application APIs), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "6": ("informative", "Structural introduction to Web application APIs; the obligations "
          "are SS6.1-6.6 (mapped to the chapter-level html5.6.x requirements).", []),
    "6.1": ("user-agent",
            "Obligations: (1) enabling and disabling scripting (the scripting flag per "
            "browsing context, sandboxed frames without allow-scripts) — mapped: html/"
            "browsers/sandboxing/ and SS5.4's inventory; (2) the script settings object "
            "model (responsible document/browsing context, API URL character encoding); "
            "(3) calling scripts, creating scripts, killing scripts; (4) runtime script "
            "errors and the report-the-error algorithm (window.onerror, ErrorEvent) — "
            "mapped: html/webappapis/scripting/reporterror.any.js; (5) the event loop "
            "(task queues, the processing model, microtask checkpoints) — mapped: html/"
            "webappapis/scripting/event-loops/ (8 cases) and unit Lite.Tests/EventLoopTests."
            "cs; (6) the event handler processing model (on* handlers, the "
            "event-handler-invocation, the scope) — mapped: html/webappapis/scripting/"
            "events/ (50 cases) and unit Lite.Tests/EventsTests.cs.", ["html5.6.1"]),
    "6.1.1": ("informative", "Scripting introduction (tutorial).", []),
    "6.1.2": ("user-agent", "Obligations: enabling and disabling scripting — the scripting "
              "flag per browsing context (sandbox without allow-scripts; the noscript "
              "parsing interplay per SS4.11.2) — mapped: html/browsers/sandboxing/.",
              ["html5.6.1"]),
    "6.1.3": ("user-agent",
              "Obligations: the scripting processing model — the script settings object, "
              "calling/creating/killing scripts (the script's execution context, the "
              "clean-up-after-running-script steps) — mapped: html/webappapis/scripting/"
              "processing-model-2/ (54 cases).", ["html5.6.1"]),
    "6.1.3.1": ("user-agent", "Obligations: definitions (script settings objects, the API "
                "URL character encoding) — carried by SS6.1.3's inventory.",
                ["html5.6.1"]),
    "6.1.3.2": ("user-agent", "Obligations: script settings for browsing contexts (the "
                "settings object's responsible document/browsing context) — carried by "
                "SS6.1.3's inventory.", ["html5.6.1"]),
    "6.1.3.3": ("user-agent", "Obligations: calling scripts — mapped: html/webappapis/"
                "scripting/processing-model-2/ (callback invocation cases).",
                ["html5.6.1"]),
    "6.1.3.4": ("user-agent", "Obligations: creating scripts (the compiled script callback "
                "with its settings object) — mapped: html/webappapis/scripting/"
                "processing-model-2/.", ["html5.6.1"]),
    "6.1.3.5": ("user-agent", "Obligations: killing scripts (the terminate-a-script rules) — "
                "mapped: named reason 'engine-side termination; no vendored case'.",
                ["html5.6.1"]),
    "6.1.3.6": ("user-agent",
                "Obligations: runtime script errors and the report-the-error algorithm — "
                "mapped: html/webappapis/scripting/reporterror.any.js and "
                "reporterror-cross-realm-method.html.", ["html5.6.1"]),
    "6.1.3.6.1": ("user-agent", "Obligations: runtime script errors in documents (window "
                  "onerror) — mapped via reporterror.any.js.", ["html5.6.1"]),
    "6.1.3.6.2": ("user-agent", "Obligations: the ErrorEvent interface — mapped: "
                  "html/webappapis/scripting/reporterror.any.js (the error event shape).",
                  ["html5.6.1"]),
    "6.1.4": ("user-agent",
              "Obligations: the event loop — task queues, the event loop processing model "
              "(select a task queue, run the task, the microtask checkpoint, update the "
              "rendering), the generic task sources — mapped: html/webappapis/scripting/"
              "event-loops/ (8 cases) and unit Lite.Tests/EventLoopTests.cs.",
              ["html5.6.1"]),
    "6.1.4.1": ("user-agent", "Obligations: event loop definitions (task queues, microtask "
                "queue checkpoint flag) — carried by SS6.1.4's inventory.", ["html5.6.1"]),
    "6.1.4.2": ("user-agent", "Obligations: the event loop processing model — mapped: html/"
                "webappapis/scripting/event-loops/ and unit Lite.Tests/EventLoopTests.cs.",
                ["html5.6.1"]),
    "6.1.4.3": ("user-agent", "Obligations: generic task sources (DOM manipulation task "
                "source etc.) — carried by SS6.1.4's inventory.", ["html5.6.1"]),
    "6.1.5": ("user-agent",
              "Obligations: events — the event handler processing model (internal raw "
              "value/compiled value/getting-setting the on* handlers, the invocation with "
              "the this-value rules, the error handling), event firing, and the events and "
              "the Window object rules — mapped: html/webappapis/scripting/events/ (50 "
              "cases) and unit Lite.Tests/EventsTests.cs (on* reflection, compilation, "
              "removal).", ["html5.6.1"]),
    "6.1.5.1": ("user-agent", "Obligations: event handlers (the internal raw/compiled "
                "value, the invocation algorithm) — mapped: html/webappapis/scripting/"
                "events/ and unit Lite.Tests/EventsTests.cs.", ["html5.6.1"]),
    "6.1.5.2": ("user-agent", "Obligations: event handlers on elements, Document and Window "
                "(the event handler IDL attribute tables incl. the body's window "
                "mirroring) — mapped: html/webappapis/scripting/events/ and the "
                "event-handler-attributes table cases.", ["html5.6.1"]),
    "6.1.5.2.1": ("informative", "IDL definitions (the handler table recap).", []),
    "6.1.5.3": ("user-agent", "Obligations: event firing — mapped: the DOM dependency's "
                "dispatch (SS3.1's events work; the events-and-messaging package's "
                "regressions in Lite.Tests/EventsTests.cs).", ["html5.6.1"]),
    "6.1.5.4": ("user-agent", "Obligations: events and the Window object (body mirrors the "
                "window handlers, the load event) — mapped: html/webappapis/scripting/"
                "events/.", ["html5.6.1"]),
    "6.2": ("user-agent",
            "Obligations: atob/btoa — the 2014 base64 algorithms (btoa encodes, atob "
            "decodes, InvalidCharacterError on invalid input; the 2014 letter's exact "
            "input rules) — mapped: html/webappapis/atob/base64.any.js.",
            ["html5.6.2"]),
    "6.3": ("user-agent",
            "Obligations: dynamic markup insertion — document.open (types and replace), "
            "document.close, document.write/writeln (the parser-blocking insertion, the "
            "ignore-opens-during-unload counter, the writing-script's write region) — "
            "mapped: html/webappapis/dynamic-markup-insertion/document-write/ (88 cases; "
            "the dynamic-markup package measured 68/88) and opening/closing-the-input-"
            "stream/ (56 cases); the residuals are the package's recorded cluster.",
            ["html5.6.3"]),
    "6.3.1": ("user-agent", "Obligations: opening the input stream (the algorithm incl. "
              "the same-document replacement, XML InvalidStateError, the reload override) "
              "— mapped: html/webappapis/dynamic-markup-insertion/opening-the-input-stream/ "
              "(53 cases).", ["html5.6.3"]),
    "6.3.2": ("user-agent", "Obligations: closing the input stream — mapped: html/"
              "webappapis/dynamic-markup-insertion/closing-the-input-stream/ (3 cases).",
              ["html5.6.3"]),
    "6.3.3": ("user-agent", "Obligations: document.write() — mapped: html/webappapis/"
              "dynamic-markup-insertion/document-write/ (88 cases).", ["html5.6.3"]),
    "6.3.4": ("user-agent", "Obligations: document.writeln() — mapped: html/webappapis/"
              "dynamic-markup-insertion/document-writeln/ (3 cases).", ["html5.6.3"]),
    "6.4": ("user-agent",
            "Obligations: the timer steps — setTimeout/setInterval semantics (clamping, "
            "the nesting level, the interval cancellation on document unload, the "
            "argument conversion, the this-value) — mapped: html/webappapis/timers/ (13 "
            "cases) and the parse-corpus-adjacent timer tasks in Lite.Tests/EventLoopTests."
            "cs.", ["html5.6.4"]),
    "6.5": ("informative", "Structural introduction to user prompts; obligations are "
            "SS6.5.1-6.5.2.", []),
    "6.5.1": ("mixed",
              "Obligations: simple dialogs (alert/confirm/prompt exist as APIs and are "
              "blockable; newline normalization) — mapped: html/webappapis/user-prompts/"
              "cannot-show-simple-dialogs/ (2 cases) and newline-normalization-manual.html "
              "(manual-evidence row); the dialog UI itself is browser chrome.",
              ["html5.6.5"]),
    "6.5.2": ("mixed",
              "Obligations: printing (window.print()) — mapped: html/webappapis/"
              "user-prompts/print-manual.html (manual-evidence row) and the print-during-"
              "unload cases; print rendering is the published screen-only scope decision.",
              ["html5.6.5"]),
    "6.6": ("informative", "Structural introduction to system state and capabilities.",
            []),
    "6.6.1": ("user-agent",
              "Obligations: the Navigator object — appCodeName/appName/appVersion/platform/"
              "userAgent/product/productSub/vendorSub reflection and the per-window "
              "instance — mapped: html/webappapis/system-state-and-capabilities/"
              "the-navigator-object/ (26 cases) and unit Lite.Tests/NavigatorTests.cs.",
              ["html5.6.6"]),
    "6.6.1.1": ("user-agent", "Obligations: client identification (userAgent/appVersion/"
                "platform/product strings; implementation-defined values with the "
                "stability guidance) — mapped: the-navigator-object/ (26 cases).",
                ["html5.6.6"]),
    "6.6.1.2": ("user-agent", "Obligations: language preferences (navigator.language/"
                "languages? (languages is post-2014) — mapped: named reason 'platform "
                "preference; the M1 static review records the observation'.",
                ["html5.6.6"]),
    "6.6.1.3": ("user-agent",
                "Obligations: custom scheme and content handlers — registerProtocolHandler/"
                "unregisterProtocolHandler/isProtocolHandlerRegistered with the "
                "validation gates (safe scheme or web+ prefix, same-origin URL, the %s "
                "placeholder) — mapped: html/webappapis/system-state-and-capabilities/"
                "the-navigator-object/ (protocol handler cases) and unit Lite.Tests/"
                "NavigatorTests.cs.", ["html5.6.6"]),
    "6.6.1.3.1": ("user-agent", "Obligations: security and privacy of protocol handlers "
                  "(the indicator/chrome rules are browser chrome) — mapped: the "
                  "validation gates at the-navigator-object/.", ["html5.6.6"]),
    "6.6.1.3.2": ("informative", "Sample user interface for protocol handlers "
                  "(non-normative).", []),
    "6.6.1.4": ("user-agent", "Obligations: manually releasing the storage mutex (the "
                "yield function; the storage mutex is a 2014 construct the engine models "
                "as a no-op) — mapped: named reason 'no vendored case; the mutex is "
                "documentation-level in this engine'.", ["html5.6.6"]),
    "6.6.1.5": ("user-agent", "Obligations: the navigator plugins (the 2014 "
                "PluginArray/MimeTypeArray interface with the navigator.plugins/mimeTypes "
                "indexed/named access) — mapped: unit Lite.Tests/NavigatorTests.cs (the PDF "
                "viewer capability surface with the two viewer plugins).", ["html5.6.6"]),
    "6.6.2": ("user-agent", "Obligations: the External interface (window.external — the "
              "obsolete surface; addSearchProvider/isSearchProviderInstalled) — mapped: "
              "named reason 'obsolete surface; no vendored case'.", ["html5.6.6"]),
})

REQUIREMENTS.update({
    "html5.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS6 batch). Chapter-level entry; decomposed to "
                 "html5.6.1-6.6. Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.6.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS6 batch, SS6.1-6.1.5). Obligations: (1) "
                 "enabling/disabling scripting — mapped: html/browsers/sandboxing/; (2) the "
                 "scripting processing model — mapped: html/webappapis/scripting/"
                 "processing-model-2/ (54 cases); (3) runtime errors and ErrorEvent — "
                 "mapped: html/webappapis/scripting/reporterror.any.js; (4) the event loop "
                 "— mapped: html/webappapis/scripting/event-loops/ (8 cases) and unit "
                 "Lite.Tests/EventLoopTests.cs; (5) the event handler model — mapped: "
                 "html/webappapis/scripting/events/ (50 cases) and unit Lite.Tests/"
                 "EventsTests.cs (on* reflection/compilation/removal and the fourteen "
                 "window handler names). Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/EventLoopTests.cs#Macrotask_DrainRunsQueuedTask",
             "assertion": "Event loop task ordering"},
            {"suite": "unit", "path": "Lite.Tests/EventsTests.cs#EventHandlerReflection_StringEmptyRemovesAndCompiles",
             "assertion": "on* handler compilation and removal"},
            {"suite": "wpt", "path": "html/webappapis/scripting/processing-model-2/window-onerror-parse-error.html",
             "assertion": "Runtime script errors report through window.onerror"},
            {"suite": "wpt", "path": "html/webappapis/scripting/event-loops/task_microtask_ordering.html",
             "assertion": "Task/microtask ordering"},
        ],
    },
    "html5.6.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS6 batch). Obligation: atob/btoa — mapped: "
                 "html/webappapis/atob/base64.any.js. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/webappapis/atob/base64.any.js",
             "assertion": "atob/btoa semantics"},
        ],
    },
    "html5.6.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS6 batch, SS6.3-6.3.4). Obligations: "
                 "document.open/close/write/writeln — mapped: html/webappapis/dynamic-"
                 "markup-insertion/document-write/ (88 cases; the dynamic-markup package "
                 "measured 68/88 with the residuals recorded), opening-the-input-stream/ "
                 "(53 cases), closing-the-input-stream/ (3 cases), document-writeln/ (3 "
                 "cases); unit Lite.Tests/DocumentWriteTests.cs (10 tests) pins the "
                 "top-level write stream. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/DocumentWriteTests.cs#DocumentWrite_WritesJoinTheTokenStream",
             "assertion": "document.write joins the parser's token stream"},
            {"suite": "wpt", "path": "html/webappapis/dynamic-markup-insertion/document-write/001.html",
             "assertion": "document.write basic insertion"},
            {"suite": "wpt", "path": "html/webappapis/dynamic-markup-insertion/opening-the-input-stream/002.html",
             "assertion": "document.open semantics"},
        ],
    },
    "html5.6.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS6 batch). Obligations: the timer steps — "
                 "mapped: html/webappapis/timers/ (13 cases) and the timer task scheduling "
                 "in unit Lite.Tests/EventLoopTests.cs. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/webappapis/timers/setinterval-settimeout-clamping.html",
             "assertion": "Timer clamping and nesting level"},
            {"suite": "wpt", "path": "html/webappapis/timers/negative-settimeout.any.js",
             "assertion": "Negative timeout clamps to 0"},
        ],
    },
    "html5.6.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS6 batch, SS6.5-6.5.2). Obligations: (1) simple "
                 "dialogs (alert/confirm/prompt are APIs; the UI is browser chrome) — "
                 "mapped: html/webappapis/user-prompts/cannot-show-simple-dialogs/ (2 "
                 "cases) and newline-normalization-manual.html (manual-evidence row); "
                 "(2) printing — mapped: html/webappapis/user-prompts/print-manual.html "
                 "(manual-evidence row; print rendering is outside the screen-only scope). "
                 "Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/webappapis/user-prompts/cannot-show-simple-dialogs/confirm-different-origin-frame.sub.html",
             "assertion": "Dialogs blocked across origins return default"},
        ],
    },
    "html5.6.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS6 batch, SS6.6-6.6.2). Obligations: (1) the "
                 "Navigator object surface — mapped: html/webappapis/system-state-and-"
                 "capabilities/the-navigator-object/ (26 cases) and unit Lite.Tests/"
                 "NavigatorTests.cs (appCodeName, per-window instance, the PDF viewer "
                 "plugin surface); (2) registerProtocolHandler validation gates — mapped: "
                 "unit Lite.Tests/NavigatorTests.cs#Navigator_RegisterProtocolHandler_Validation; "
                 "(3) language preferences and navigator.onLine — named reasons recorded "
                 "(platform observation; the M1 static review records the fixed onLine "
                 "gap); (4) storage mutex yield — named reason 'documentation-level in "
                 "this engine'; (5) window.external — named reason 'obsolete surface; no "
                 "vendored case'. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/NavigatorTests.cs#Navigator_PdfViewerSurface",
             "assertion": "navigator.plugins/mimeTypes legacy surface"},
            {"suite": "wpt", "path": "html/webappapis/system-state-and-capabilities/the-navigator-object/navigator.any.js",
             "assertion": "Navigator identity and surface"},
        ],
    },
})


# ---------------------------------------------------------------------------
# Batch 10 — chapter 7 (User interaction), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "7": ("informative", "Structural introduction to user interaction; the obligations map "
          "to html5.7.", []),
    "7.1": ("user-agent",
            "Obligations: the hidden attribute — hidden elements must not render (the UA "
            "stylesheet display:none per SS10.3.1) and HTMLElement.hidden reflects presence "
            "— mapped: html/editing/the-hidden-attribute/ (25 cases).", ["html5.7"]),
    "7.2": ("user-agent",
            "Obligations: inert subtrees — a subtree made inert (hidden elements, the "
            "2014 inert rules for blocked elements) is untargetable and unfocusable — "
            "mapped: html/editing/the-hidden-attribute/ and named reason 'the 2014 letter's "
            "inert-subtree rules bind through rendering/focus; the focused cases live in "
            "the focus family'.", ["html5.7"]),
    "7.3": ("user-agent",
            "Obligations: activation — the activation behaviour model (run synthetic "
            "click, pre/post-click activation steps, the click event's trusted/disabled "
            "rules) — mapped: html/editing/activation/ (2 cases) and the testdriver "
            "activation work (the input pipeline dispatches trusted clicks per the "
            "Milestone 3 checkpoint).", ["html5.7"]),
    "7.4": ("user-agent",
            "Obligations: the focus model — the focusing steps, focus/focusin/blur/"
            "focusout firing, document.activeElement and the focusable-area model — "
            "mapped: html/interaction/focus/ (194 cases) and html/browsers/the-window-"
            "object/focus.window.js; the Milestone 3 testdriver work pinned the "
            "engine's focus dispatch.", ["html5.7"]),
    "7.4.1": ("user-agent",
              "Obligations: sequential focus navigation and tabindex (the "
              "sequential-focus-navigation order, tabindex parsing and its states) — "
              "mapped: html/interaction/focus/sequential-focus-navigation-and-the-"
              "tabindex-attribute/ (7 cases).", ["html5.7"]),
    "7.4.2": ("user-agent",
              "Obligations: focus management — the autofocus processing (SS4.10.19.7 "
              "consumes the focusing steps) — mapped: html/interaction/focus/"
              "the-autofocus-attribute/ (26 cases).", ["html5.7"]),
    "7.4.3": ("user-agent",
              "Obligations: document-level focus APIs (document.hasFocus, "
              "document.activeElement) — mapped: html/interaction/focus/"
              "document-level-focus-apis/ (2 cases).", ["html5.7"]),
    "7.4.4": ("user-agent",
              "Obligations: element-level focus APIs (focus()/blur(), the tabindex "
              "focusability rule) — mapped: html/interaction/focus/processing-model/ (8 "
              "cases) and focus-management/ (2 cases).", ["html5.7"]),
    "7.5": ("informative", "Structural introduction to keyboard shortcuts.", []),
    "7.5.1": ("informative", "Introduction (tutorial).", []),
    "7.5.2": ("user-agent",
              "Obligations: the accesskey attribute (accessKeyLabel computation; the "
              "platform-derived label) — mapped: named reason 'no vendored accesskey "
              "case; reflection carried at html5.3.2's inventory'.", ["html5.7"]),
    "7.5.3": ("user-agent",
              "Obligations: the accesskey processing model (key events run the activation "
              "behaviour of the focused-vs-inactive-element rules) — mapped: named reason "
              "'no vendored case; the keyboard route is the testdriver path'.",
              ["html5.7"]),
    "7.6": ("informative", "Structural introduction to editing; the execCommand surface is "
            "the pinned [EDITING] dependency (html5.dependency.html-editing-apis).", []),
    "7.6.1": ("user-agent",
              "Obligations: contenteditable — the inherit/true/false/plaintext-only "
              "states, isContentEditable resolution, the editing host model — mapped: "
              "html/editing/editing-0/contenteditable/ (7 cases) and unit Lite.Tests/"
              "EditingTests.cs (contentEditable reflection + isContentEditable).",
              ["html5.7"]),
    "7.6.2": ("user-agent",
              "Obligations: designMode (the getter/setter over the document's editing "
              "state) — mapped: html/editing/editing-0/making-entire-documents-editable-"
              "the-designmode-idl-attribute/ (4 cases) and unit Lite.Tests/EditingTests.cs.",
              ["html5.7"]),
    "7.6.3": ("informative", "Best practices for in-page editors (informative).", []),
    "7.6.4": ("user-agent",
              "Obligations: the editing APIs ([EDITING] — execCommand/queryCommand*; "
              "required dependency html5.dependency.html-editing-apis per the plan's "
              "published decision) — mapped: unit Lite.Tests/EditingTests.cs (the "
              "execCommand command set the reviewed cluster measures) and the editing "
              "root's reviewed-failing queue.", ["html5.7"]),
    "7.6.5": ("user-agent",
              "Obligations: spelling and grammar checking (the spellcheck attribute's "
              "states and reflection; the checker itself is platform) — mapped: html/"
              "editing/editing-0/spelling-and-grammar-checking/ (12 cases).", ["html5.7"]),
})

REQUIREMENTS.update({
    "html5.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS7 batch). Chapter-level entry covering "
                 "SS7.1-7.6. Obligations: (1) hidden attribute — mapped: html/editing/"
                 "the-hidden-attribute/ (25 cases); (2) inert subtrees — mapped: the same "
                 "family + named reason 'the 2014 inert rules bind through rendering/"
                 "focus'; (3) activation — mapped: html/editing/activation/ and the "
                 "testdriver activation fixtures; (4) the focus model incl. tabindex/"
                 "autofocus/hasFocus/focus() — mapped: html/interaction/focus/ (194 cases) "
                 "and html/browsers/the-window-object/focus.window.js; (5) accesskey — "
                 "named reason 'no vendored case; keyboard route is the testdriver path'; "
                 "(6) contenteditable/designMode — mapped: html/editing/editing-0/ and "
                 "unit Lite.Tests/EditingTests.cs; (7) editing APIs — the pinned "
                 "[EDITING] dependency (html5.dependency.html-editing-apis) carries "
                 "execCommand obligations; (8) spellcheck — mapped: html/editing/editing-0/"
                 "spelling-and-grammar-checking/. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/editing/the-hidden-attribute/hidden-1a.html",
             "assertion": "hidden attribute semantics"},
            {"suite": "wpt", "path": "html/interaction/focus/sequential-focus-navigation-and-the-tabindex-attribute/focus-tabindex-order.html",
             "assertion": "tabindex sequential focus navigation"},
            {"suite": "wpt", "path": "html/interaction/focus/document-level-focus-apis/document-has-system-focus.html",
             "assertion": "document.hasFocus"},
            {"suite": "unit", "path": "Lite.Tests/EditingTests.cs#ContentEditable_ReflectionAndInheritance",
             "assertion": "contentEditable reflection and isContentEditable"},
        ],
    },
})




# ---------------------------------------------------------------------------
# Batch 11 — chapters 8 (The HTML syntax) + 9 (The XHTML syntax), reviewed 2026-11-18
# ---------------------------------------------------------------------------
# Tokenizer states (8.2.4.x) and insertion modes (8.2.5.4.x): one-line obligation
# summaries; the machine evidence is the tokenizer corpus (vendor/html5lib-tests/
# tokenizer/*.test at the html5-tokenizer gate) and the tree-construction corpus
# (html/syntax/parsing/resources/*.dat at the html5-parse gate), both decided at
# Milestone 2. Each state's obligations are named in the rationale; the corpus
# case mapping is recorded on the chapter requirement html5.8.2/html5.8.
SECTIONS_REVIEW.update({
    "8": ("mixed",
          "Obligations: the chapter defines the writing rules (authoring) and the "
          "parsing/serialization algorithms (user-agent); the split is carried by the "
          "child sections.", ["html5.8"]),
    "8.1": ("informative", "Writing HTML documents (the authoring syntax rules); the "
            "parser's tolerance for the same constructs is SS8.2.", []),
    "8.1.1": ("author", "The DOCTYPE authoring rules (the html doctype; obsolete "
              "doctypes are author-invalid but parser-defined).", []),
    "8.1.2": ("author", "Element authoring rules.", []),
    "8.1.2.1": ("author", "Start tag authoring rules.", []),
    "8.1.2.2": ("author", "End tag authoring rules.", []),
    "8.1.2.3": ("author", "Attribute authoring rules (syntax; the parser tolerates the "
                "quoted/unquoted forms per SS8.2.4.34-8.2.4.42).", []),
    "8.1.2.4": ("author", "Optional tag omission authoring rules (the parser's implied "
                "end tags are SS8.2.5.3).", []),
    "8.1.2.5": ("author", "Restrictions on content models (authoring).", []),
    "8.1.2.6": ("author", "Restrictions on the contents of raw text and escapable raw "
                "text elements (authoring; the parser side is SS8.2.4.5/8.2.4.6).", []),
    "8.1.3": ("author", "Text authoring rules.", []),
    "8.1.3.1": ("author", "Newlines authoring rule (CRLF normalisation; the parser "
                "normalizes too per SS8.2.2.5).", []),
    "8.1.4": ("author", "Character reference authoring rules (the parser side is "
                "SS8.2.4.69 and SS8.5).", []),
    "8.1.5": ("author", "CDATA section authoring rules (foreign content only; the "
                "tokenizer's CDATA state is SS8.2.4.68).", []),
    "8.1.6": ("author", "Comment authoring rules (the parser tolerates the rest per "
                "SS8.2.4.46-8.2.4.51).", []),
    "8.2": ("user-agent",
            "Obligations: parsing HTML documents — the parsing model, the input byte "
            "stream and encoding determination, parse state, tokenization, tree "
            "construction, the end steps, fragment parsing, serialization, and the "
            "named character references; the machine evidence is the pinned corpora at "
            "the html5-parse and html5-tokenizer gates (Milestone 2: tree-construction "
            "decided 1,889/1,891 + 2 runner-exclusions, tokenizer decided 7,052/7,052 + "
            "1).", ["html5.8.2"]),
    "8.2.1": ("informative", "Overview of the parsing model (implementation guidance "
              "recap; no independent obligation).", []),
    "8.2.2": ("user-agent",
              "Obligations: the input byte stream — decoding per the encoding "
              "determination, the BOM, the change-the-encoding restart, the preprocessing "
              "(CRLF/CR normalisation, NUL) — mapped: unit Lite.Tests/EncodingSnifferTests."
              "cs (10 cases) and the parse corpus.", ["html5.8.2"]),
    "8.2.2.1": ("user-agent", "Obligations: parsing with a known character encoding "
                "(decode with the given encoding) — mapped: the EncodingTransportTests "
                "transport-decode cases.", ["html5.8.2"]),
    "8.2.2.2": ("user-agent", "Obligations: determining the character encoding (BOM, "
                "transport, prescan, meta charset, the UTF-8 fallback and restart) — "
                "mapped: unit Lite.Tests/EncodingSnifferTests.cs and Lite.Tests/"
                "EncodingTransportTests.cs.", ["html5.8.2"]),
    "8.2.2.3": ("user-agent", "Obligations: character encodings (the supported encoding "
                "table; UTF-8 required; the label handling) — mapped: the encoding "
                "dependency's suite (encoding/ root) per the plan.", ["html5.8.2"]),
    "8.2.2.4": ("user-agent", "Obligations: changing the encoding while parsing (the "
                "restart rules and the abort conditions) — mapped: unit Lite.Tests/"
                "EncodingSnifferTests.cs#LateMetaDeclaration_RestartsTheDecode.",
                ["html5.8.2"]),
    "8.2.2.5": ("user-agent", "Obligations: preprocessing the input stream (CRLF/CR "
                "normalisation, NUL handling) — mapped: the parse corpus.", ["html5.8.2"]),
    "8.2.3": ("user-agent",
              "Obligations: parse state — the insertion mode, the stack of open "
              "elements, the list of active formatting elements, the element pointers "
              "and the other parsing state flags; carried by the tree-construction "
              "corpus.", ["html5.8.2"]),
    "8.2.3.1": ("user-agent", "Obligations: the insertion mode (the mode switch rules) — "
                "carried by the tree-construction corpus.", ["html5.8.2"]),
    "8.2.3.2": ("user-agent", "Obligations: the stack of open elements (the stack "
                "operations, the in-scope checks, the special-element categories) — "
                "carried by the tree-construction corpus.", ["html5.8.2"]),
    "8.2.3.3": ("user-agent", "Obligations: the list of active formatting elements (the "
                "Noah's Ark clause, the reconstruction, markers) — carried by the "
                "tree-construction corpus (adoption agency cases).", ["html5.8.2"]),
    "8.2.3.4": ("user-agent", "Obligations: the element pointers (head/form pointers) — "
                "carried by the tree-construction corpus.", ["html5.8.2"]),
    "8.2.3.5": ("user-agent", "Obligations: other parsing state flags (scripting flag, "
                "frameset-ok, already-started script, quirks/compatMode) — mapped: the "
                "parse corpus's scripting-flag and compatMode cases.", ["html5.8.2"]),
})

_TOK = [
    ("8.2.4", "tokenizer (the state machine and its error reporting; the machine "
     "evidence is the tokenizer corpus — 7,052 decided cases at the html5-tokenizer "
     "gate)", ["html5.8.2"]),
    ("8.2.4.1", "Data state (character and EOF emission)", ["html5.8.2"]),
    ("8.2.4.2", "Character reference in data state", ["html5.8.2"]),
    ("8.2.4.3", "RCDATA state", ["html5.8.2"]),
    ("8.2.4.4", "Character reference in RCDATA state", ["html5.8.2"]),
    ("8.2.4.5", "RAWTEXT state", ["html5.8.2"]),
    ("8.2.4.6", "Script data state", ["html5.8.2"]),
    ("8.2.4.7", "PLAINTEXT state", ["html5.8.2"]),
    ("8.2.4.8", "Tag open state (any-other → bogus comment; parse error forms)", ["html5.8.2"]),
    ("8.2.4.9", "End tag open state", ["html5.8.2"]),
    ("8.2.4.10", "Tag name state", ["html5.8.2"]),
    ("8.2.4.11", "RCDATA less-than sign state", ["html5.8.2"]),
    ("8.2.4.12", "RCDATA end tag open state", ["html5.8.2"]),
    ("8.2.4.13", "RCDATA end tag name state", ["html5.8.2"]),
    ("8.2.4.14", "RAWTEXT less-than sign state", ["html5.8.2"]),
    ("8.2.4.15", "RAWTEXT end tag open state", ["html5.8.2"]),
    ("8.2.4.16", "RAWTEXT end tag name state", ["html5.8.2"]),
    ("8.2.4.17", "Script data less-than sign state", ["html5.8.2"]),
    ("8.2.4.18", "Script data end tag open state", ["html5.8.2"]),
    ("8.2.4.19", "Script data end tag name state", ["html5.8.2"]),
    ("8.2.4.20", "Script data escape start state", ["html5.8.2"]),
    ("8.2.4.21", "Script data escape start dash state", ["html5.8.2"]),
    ("8.2.4.22", "Script data escaped state", ["html5.8.2"]),
    ("8.2.4.23", "Script data escaped dash state", ["html5.8.2"]),
    ("8.2.4.24", "Script data escaped dash dash state", ["html5.8.2"]),
    ("8.2.4.25", "Script data escaped less-than sign state", ["html5.8.2"]),
    ("8.2.4.26", "Script data escaped end tag open state", ["html5.8.2"]),
    ("8.2.4.27", "Script data escaped end tag name state", ["html5.8.2"]),
    ("8.2.4.28", "Script data double escape start state", ["html5.8.2"]),
    ("8.2.4.29", "Script data double escaped state", ["html5.8.2"]),
    ("8.2.4.30", "Script data double escaped dash state", ["html5.8.2"]),
    ("8.2.4.31", "Script data double escaped dash dash state", ["html5.8.2"]),
    ("8.2.4.32", "Script data double escaped less-than sign state", ["html5.8.2"]),
    ("8.2.4.33", "Script data double escape end state", ["html5.8.2"]),
    ("8.2.4.34", "Before attribute name state", ["html5.8.2"]),
    ("8.2.4.35", "Attribute name state", ["html5.8.2"]),
    ("8.2.4.36", "After attribute name state", ["html5.8.2"]),
    ("8.2.4.37", "Before attribute value state", ["html5.8.2"]),
    ("8.2.4.38", "Attribute value (double-quoted) state", ["html5.8.2"]),
    ("8.2.4.39", "Attribute value (single-quoted) state", ["html5.8.2"]),
    ("8.2.4.40", "Attribute value (unquoted) state", ["html5.8.2"]),
    ("8.2.4.41", "Character reference in attribute value state", ["html5.8.2"]),
    ("8.2.4.42", "After attribute value (quoted) state", ["html5.8.2"]),
    ("8.2.4.43", "Self-closing start tag state", ["html5.8.2"]),
    ("8.2.4.44", "Bogus comment state", ["html5.8.2"]),
    ("8.2.4.45", "Markup declaration open state", ["html5.8.2"]),
    ("8.2.4.46", "Comment start state", ["html5.8.2"]),
    ("8.2.4.47", "Comment start dash state", ["html5.8.2"]),
    ("8.2.4.48", "Comment state", ["html5.8.2"]),
    ("8.2.4.49", "Comment end dash state", ["html5.8.2"]),
    ("8.2.4.50", "Comment end state", ["html5.8.2"]),
    ("8.2.4.51", "Comment end bang state", ["html5.8.2"]),
    ("8.2.4.52", "DOCTYPE state", ["html5.8.2"]),
    ("8.2.4.53", "Before DOCTYPE name state", ["html5.8.2"]),
    ("8.2.4.54", "DOCTYPE name state", ["html5.8.2"]),
    ("8.2.4.55", "After DOCTYPE name state", ["html5.8.2"]),
    ("8.2.4.56", "After DOCTYPE public keyword state", ["html5.8.2"]),
    ("8.2.4.57", "Before DOCTYPE public identifier state", ["html5.8.2"]),
    ("8.2.4.58", "DOCTYPE public identifier (double-quoted) state", ["html5.8.2"]),
    ("8.2.4.59", "DOCTYPE public identifier (single-quoted) state", ["html5.8.2"]),
    ("8.2.4.60", "After DOCTYPE public identifier state", ["html5.8.2"]),
    ("8.2.4.61", "Between DOCTYPE public and system identifiers state", ["html5.8.2"]),
    ("8.2.4.62", "After DOCTYPE system keyword state", ["html5.8.2"]),
    ("8.2.4.63", "Before DOCTYPE system identifier state", ["html5.8.2"]),
    ("8.2.4.64", "DOCTYPE system identifier (double-quoted) state", ["html5.8.2"]),
    ("8.2.4.65", "DOCTYPE system identifier (single-quoted) state", ["html5.8.2"]),
    ("8.2.4.66", "After DOCTYPE system identifier state", ["html5.8.2"]),
    ("8.2.4.67", "Bogus DOCTYPE state", ["html5.8.2"]),
    ("8.2.4.68", "CDATA section state", ["html5.8.2"]),
    ("8.2.4.69", "Tokenizing character references", ["html5.8.2"]),
]
for clause, name, reqs in _TOK:
    SECTIONS_REVIEW[clause] = ("user-agent",
                               f"Obligations: the {name} of the tokenizer (token emission, "
                               f"error conditions and state transitions per the state's "
                               f"letter); carried by the tokenizer corpus at the "
                               f"html5-tokenizer gate.", reqs)

SECTIONS_REVIEW.update({
    "8.2.5": ("user-agent",
              "Obligations: tree construction — node creation and insertion, the "
              "insertion modes, foreign content, and the end steps; the machine "
              "evidence is the tree-construction corpus (1,889 decided cases + 2 "
              "runner-exclusions at the html5-parse gate).", ["html5.8.2"]),
    "8.2.5.1": ("user-agent",
                "Obligations: creating and inserting nodes — createElementNS in the "
                "right namespace, the adjusted local names, document.write-time "
                "insertion, foster parenting, the form-element pointer association, and "
                "the template-contents owner rules — carried by the tree-construction "
                "corpus.", ["html5.8.2"]),
    "8.2.5.2": ("user-agent", "Obligations: parsing elements that contain only text "
                "(title/textarea RCDATA, style/xmp/iframe/noembed/noframes RAWTEXT, "
                "script/plaintext handling) — carried by the tree-construction corpus.",
                ["html5.8.2"]),
    "8.2.5.3": ("user-agent", "Obligations: closing elements that have implied end tags "
                "(the generate-implied-end-tags list) — carried by the tree-construction "
                "corpus.", ["html5.8.2"]),
    "8.2.5.4": ("user-agent",
                "Obligations: the rules for parsing tokens in HTML content — the "
                "insertion mode dispatch; the modes are the child sections; carried by "
                "the tree-construction corpus.", ["html5.8.2"]),
})

_MODES = [
    ("8.2.5.4.1", "initial insertion mode", "the DOCTYPE/com-comment/whitespace rules and the quirks switch"),
    ("8.2.5.4.2", "before html insertion mode", "html element synthesis, the any-other reprocessing"),
    ("8.2.5.4.3", "before head insertion mode", "head synthesis; head/body pointer rules"),
    ("8.2.5.4.4", "in head insertion mode", "meta/link/style/base/title/script handling and the in-head end rules"),
    ("8.2.5.4.5", "in head noscript insertion mode", "the scripting-disabled noscript handling"),
    ("8.2.5.4.6", "after head insertion mode", "body/frameset synthesis and reprocessing"),
    ("8.2.5.4.7", "in body insertion mode", "the largest mode: text, formatting elements, the adoption agency, tables/framesets dispatch, implied end tags, the character handling"),
    ("8.2.5.4.8", "text insertion mode", "raw-text/RCDATA element closing"),
    ("8.2.5.4.9", "in table insertion mode", "table-content dispatch and the foster-parenting fallback"),
    ("8.2.5.4.10", "in table text insertion mode", "table text buffering and whitespace discrimination"),
    ("8.2.5.4.11", "in caption insertion mode", "caption closing rules"),
    ("8.2.5.4.12", "in column group insertion mode", "col/colgroup handling"),
    ("8.2.5.4.13", "in table body insertion mode", "tbody/tr transitions"),
    ("8.2.5.4.14", "in row insertion mode", "cell insertion and the cell-end pop rules"),
    ("8.2.5.4.15", "in cell insertion mode", "cell content and cell-end popping"),
    ("8.2.5.4.16", "in select insertion mode", "select content handling (the fork's ignore-unlisted rule, patch 012)"),
    ("8.2.5.4.17", "in select in table insertion mode", "table-token dispatch inside select"),
    ("8.2.5.4.18", "in template insertion mode", "template mode dispatch and the template insertion mode stack"),
    ("8.2.5.4.19", "after body insertion mode", "the body-end and any-other rules"),
    ("8.2.5.4.20", "in frameset insertion mode", "frameset/frame content"),
    ("8.2.5.4.21", "after frameset insertion mode", "the whitespace filtering (patch 014)"),
    ("8.2.5.4.22", "after after body insertion mode", "the trailing comment/DOCTYPE rules"),
    ("8.2.5.4.23", "after after frameset insertion mode", "the frameset trailing rules"),
]
for clause, name, detail in _MODES:
    SECTIONS_REVIEW[clause] = ("user-agent",
                               f"Obligations: the {name} — {detail}; carried by the "
                               f"tree-construction corpus at the html5-parse gate.",
                               ["html5.8.2"])

SECTIONS_REVIEW.update({
    "8.2.5.5": ("user-agent",
                "Obligations: the rules for parsing tokens in foreign content — the "
                "MathML/SVG integration points, the breakout/tags-to-adjust tables, and "
                "the namespace transitions — carried by the tree-construction corpus "
                "(math.dat/svg.dat/foreign-fragment.dat).", ["html5.8.2"]),
    "8.2.6": ("user-agent", "Obligations: the end (the stop-parsing steps: delayed "
              "load event, the queue interaction) — mapped: the load-event cases in the "
              "browsers family.", ["html5.8.2"]),
    "8.2.7": ("user-agent", "Obligations: coercing an HTML DOM into an infoset (the "
              "rules for XML tool interop: attributes, doctype, text runs) — named "
              "reason 'XML-tool interop conditional; no vendored case'.", ["html5.8.2"]),
    "8.2.8": ("informative", "An introduction to error handling and strange cases in "
              "the parser (explanatory discussion; non-normative).", []),
    "8.2.8.1": ("informative", "Misnested tags: <b><i></b></i> (explanatory).", []),
    "8.2.8.2": ("informative", "Misnested tags: <b><p></b></p> (explanatory).", []),
    "8.2.8.3": ("informative", "Unexpected markup in tables (explanatory).", []),
    "8.2.8.4": ("informative", "Scripts that modify the page as it is being parsed "
                "(explanatory).", []),
    "8.2.8.5": ("informative", "The execution of scripts that are moving across "
                "multiple documents (explanatory).", []),
    "8.2.8.6": ("informative", "Unclosed formatting elements (explanatory).", []),
    "8.3": ("user-agent",
            "Obligations: serializing HTML fragments — the serializer algorithm (the "
            "escaping rules, the attribute quoting, void/empty elements, the "
            "outerHTML/innerHTML surface) — mapped: dom/nodes/ (innerHTML/outerHTML "
            "cases) and the M2 serialization work (engine-origin sheets hidden from "
            "serialization, unit-tested).", ["html5.8.3"]),
    "8.4": ("user-agent",
            "Obligations: parsing HTML fragments — the fragment parsing algorithm, the "
            "context element state (the fragment case's stack/reset) and the form "
            "pointer — mapped: the tree-construction corpus's fragment cases "
            "(tests_innerHTML_1.dat and the fragment runs of every .dat file).",
            ["html5.8.4"]),
    "8.5": ("user-agent",
            "Obligations: the named character references table (the entity names and "
            "values; consumed by tokenizing character references SS8.2.4.69) — mapped: "
            "the tokenizer corpus's namedEntities.test (the entity family ran "
            "with a page-level timeout at M2 - the known recorded state) and "
            "the fork's entity fixes (patches 015-019).", ["html5.8.5"]),
    "9": ("informative", "Structural introduction to the XHTML syntax.", []),
    "9.1": ("author", "Writing XHTML documents (authoring: well-formedness, the media "
            "type rules, the required XML declaration rules).", []),
    "9.2": ("user-agent",
            "Obligations: parsing XHTML documents — XML documents labelled with an XML "
            "MIME type parse with an XML parser, XHTML namespace handling, the error "
            "page on non-well-formed input, and the parse rules for the XHTML "
            "script/noscript variants — mapped: the XML document tests (dom/nodes "
            ".xhtml cases incl. document-compatmode-04.xhtml, title.text-02.xhtml) and "
            "unit Lite.Tests/XhtmlTests.cs.", ["html5.9.2"]),
    "9.3": ("user-agent",
            "Obligations: serializing XHTML fragments — the XML serialization rules "
            "(the template/content additions) — mapped: html/semantics/scripting-1/"
            "the-template-element/additions-to-serializing-xhtml-documents/"
            "outerhtml.html and the .xhtml serialization cases.", ["html5.9.3"]),
    "9.4": ("user-agent",
            "Obligations: parsing XHTML fragments — the fragment parsing algorithm in "
            "XML (context element, the namespace rules) — mapped: named reason 'XML "
            "fragment parsing; exercised by the .xhtml fragment cases in dom/nodes'.",
            ["html5.9.4"]),
})

REQUIREMENTS.update({
    "html5.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS8 batch). Chapter-level entry; decomposed "
                 "to html5.8.1-8.5. Recorded as the mapped justification for its empty "
                 "test list.",
    },
    "html5.8.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS8 batch). Section 8.1 (Writing HTML "
                 "documents) is authoring syntax; the parser's tolerance for the same "
                 "constructs is SS8.2 (mapped by the corpora). Recorded as the mapped "
                 "justification for its empty test list.",
    },
    "html5.8.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS8 batch, SS8.2-8.2.8). Obligations: the "
                 "parsing pipeline — input byte stream/encoding (mapped: unit Lite.Tests/"
                 "EncodingSnifferTests.cs, Lite.Tests/EncodingTransportTests.cs), parse "
                 "state, tokenization (68 states), tree construction (the insertion "
                 "modes + foreign content), the end steps, fragment parsing, and "
                 "serialization. Machine evidence: the parse corpus html/syntax/parsing/"
                 "resources/ (all 62 .dat files; tree-construction decided 1,889/1,891 + "
                 "2 runner-exclusions at the html5-parse gate: scripted_webkit01.dat "
                 "cases 0/1 are the pinned streaming-insertion exclusions) and the "
                 "tokenizer corpus vendor/html5lib-tests/tokenizer/ (15 .test files; "
                 "decided 7,052/7,052 + 1 runner-exclusion — the U+FFFF EOF-sentinel "
                 "case — at the html5-tokenizer gate). Known reviewed clusters (the "
                 "M2/M4 queues): adoption agency, semicolon-less entities, --!> comment "
                 "ends, foreign-content tr insertion, menuitem, plaintext. Status stays "
                 "untested; the gates are html5-parse/html5-tokenizer, not the html5 "
                 "gate.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/EncodingSnifferTests.cs#LateMetaDeclaration_RestartsTheDecode",
             "assertion": "The encoding restart rules"},
            {"suite": "wpt", "path": "html/syntax/parsing/resources/tests1.dat",
             "assertion": "Tree construction corpus"},
            {"suite": "wpt", "path": "html/syntax/parsing/resources/foreign-fragment.dat",
             "assertion": "Foreign content and fragment cases"},
        ],
    },
    "html5.8.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS8 batch). Obligations: the HTML fragment "
                 "serializer — mapped: dom/nodes/ innerHTML/outerHTML cases and the M2 "
                 "serialization units (engine-origin sheets hidden at every depth; "
                 "template contents re-cloned deep). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/syntax/serializing-html-fragments/outerHTML.html",
             "assertion": "HTML fragment serialization"},
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-template-element/innerhtml-on-templates/innerhtml.html",
             "assertion": "innerHTML parsing and serialization on templates"},
        ],
    },
    "html5.8.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS8 batch). Obligations: the fragment "
                 "parsing algorithm — mapped: the tree-construction corpus's fragment "
                 "runs (tests_innerHTML_1.dat and every .dat's #script-fragment cases). "
                 "Status stays untested.",
    },
    "html5.8.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS8 batch). Obligation: the named character "
                 "references table — mapped: the parse corpus's named-character-"
                 "references cases (the recorded page-level timeout is the M2 cluster's "
                 "known state; the fork's entity patches 015-019 landed against it). "
                 "Status stays untested.",
    },
    "html5.9": {
        "notes": "Reviewed 2026-11-18 (H10 SS9 batch). Chapter-level entry; decomposed "
                 "to html5.9.1-9.4. Recorded as the mapped justification for its empty "
                 "test list.",
    },
    "html5.9.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS9 batch). Section 9.1 (Writing XHTML "
                 "documents) is authoring. Recorded as the mapped justification for its "
                 "empty test list.",
    },
    "html5.9.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS9 batch). Obligations: XHTML parsing (XML "
                 "parser, XHTML namespace, error pages, the XHTML script/noscript "
                 "variants) — mapped: unit Lite.Tests/XhtmlTests.cs and the .xhtml "
                 "document tests (dom/nodes, html/semantics). Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/XhtmlTests.cs#XhtmlDocument_ParsesWithXmlCaseSensitivity",
             "assertion": "XHTML documents parse with XML case sensitivity"},
        ],
    },
    "html5.9.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS9 batch). Obligations: XHTML fragment "
                 "serialization — mapped: html/semantics/scripting-1/the-template-element/"
                 "additions-to-serializing-xhtml-documents/outerhtml.html. Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/semantics/scripting-1/the-template-element/additions-to-serializing-xhtml-documents/outerhtml.html",
             "assertion": "XHTML outerHTML serialization"},
        ],
    },
    "html5.9.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS9 batch). Obligation: XHTML fragment "
                 "parsing — mapped: named reason 'XML fragment parsing; exercised by "
                 "the .xhtml fragment cases in dom/nodes'. Status stays untested.",
    },
})




# ---------------------------------------------------------------------------
# Batch 12 — chapters 10 (Rendering) + 11 (Obsolete) + 12 (IANA), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "10": ("informative", "Structural introduction to Rendering; the rendering "
           "obligations are SS10.2-10.9 (the suggested default rendering; supporting it "
           "is optional per SS2.2.1 but this profile's screen-rendering scope includes "
           "the UA stylesheet and presentational hints).", []),
    "10.1": ("informative", "Rendering introduction (non-normative recap).", []),
    "10.2": ("user-agent",
             "Obligations: the CSS user agent style sheet and presentational hints — the "
             "UA stylesheet rules and the presentational-hint layer are normative parts "
             "of the suggested default rendering — mapped: html/rendering/"
             "the-css-user-agent-style-sheet-and-presentational-hints/ (5 cases) and "
             "html/rendering/unmapped-attributes.html; the css21 track's UA sheet work "
             "carries the CSS-side obligations.", ["html5.10.2"]),
    "10.3": ("user-agent",
             "Obligations: non-replaced elements — the per-group UA stylesheet rules "
             "(hidden elements, the page, flow/phrasing content, bidi, quotes, sections "
             "and headings, lists, tables, margin-collapsing quirks, form controls, hr, "
             "fieldset/legend) — mapped: html/rendering/non-replaced-elements/ (239 "
             "cases) including the-page (33), lists (32), tables (37), "
             "the-fieldset-and-legend-elements (85), the-hr-element-0 (7).",
             ["html5.10.3"]),
    "10.3.1": ("user-agent", "Obligations: hidden elements (the display:none rules for "
               "area/base/colgroup/command/datalist/head/source/track/template and the "
               "input type=hidden family; the script/output rules) — mapped: html/"
               "rendering/non-replaced-elements/ and html/semantics/document-metadata/"
               "the-style-element/ display cases.", ["html5.10.3"]),
    "10.3.2": ("user-agent", "Obligations: the page (body/html display, the margin "
               "rules, the onbeforeunload-focused styling) — mapped: html/rendering/"
               "non-replaced-elements/the-page/ (33 cases).", ["html5.10.3"]),
    "10.3.3": ("user-agent", "Obligations: flow content display rules (address/article/"
               "aside/.../div block display; the details/summary interactive rules) — "
               "mapped: html/rendering/non-replaced-elements/flow-content-0/ (10 cases) "
               "and html/rendering/the-details-element/ (38 cases).", ["html5.10.3"]),
    "10.3.4": ("user-agent", "Obligations: phrasing content rendering (ruby/wbr/br/"
               "nobr? rules; the br line-break and wbr opportunity rules; the "
               "hidden-but-flowing details) — mapped: html/rendering/non-replaced-"
               "elements/phrasing-content-0/ (8 cases).", ["html5.10.3"]),
    "10.3.5": ("user-agent", "Obligations: bidirectional text — the dir/bdi/bdo/br/pre/"
               "textarea/wbr UA rules with unicode-bidi/direction (requirements on all "
               "UAs per SS3.2.6.2) — mapped: html/rendering/bidi-rendering/ (3 cases) "
               "and unit Lite.Tests/BidiBoxModelTests.cs.", ["html5.10.3"]),
    "10.3.6": ("user-agent", "Obligations: quotes (the q/blockquote/ins/del quote rules "
               "with the content property) — mapped: named reason 'no dedicated quote "
               "reftest vendored; the css21 generated-content track carries the content "
               "property'.", ["html5.10.3"]),
    "10.3.7": ("user-agent", "Obligations: sections and headings (the h1-h6/font-weight/"
               "font-size ladder) — mapped: html/rendering/sections/ (1 case) and "
               "named reason 'the heading ladder reftests live under html/rendering/"
               "non-replaced-elements/'.", ["html5.10.3"]),
    "10.3.8": ("user-agent", "Obligations: lists (ul/ol/li/menu/dir display and the "
               "numbering markers) — mapped: html/rendering/non-replaced-elements/"
               "lists/ (32 cases).", ["html5.10.3"]),
    "10.3.9": ("user-agent", "Obligations: tables (the table model display chain, "
               "caption, colgroup, alignment, border rules) — mapped: html/rendering/"
               "non-replaced-elements/tables/ (37 cases); the css21 table track "
               "carries the CSS-side table layout obligations.", ["html5.10.3"]),
    "10.3.10": ("user-agent", "Obligations: margin collapsing quirks (the body margin "
                "quirk) — mapped: named reason 'quirks-mode margin rules; the css21 "
                "track owns margin collapsing'.", ["html5.10.3"]),
    "10.3.11": ("user-agent", "Obligations: form controls (the fieldset/legend select "
                "rules) — mapped: html/rendering/non-replaced-elements/form-controls/ "
                "(10 cases).", ["html5.10.3"]),
    "10.3.12": ("user-agent", "Obligations: the hr element rendering (the border/"
                "margin UA rules) — mapped: html/rendering/non-replaced-elements/"
                "the-hr-element-0/ (7 cases).", ["html5.10.3.12"]),
    "10.3.13": ("user-agent", "Obligations: the fieldset and legend rendering (the "
                "fieldset border and legend positioning) — mapped: html/rendering/"
                "non-replaced-elements/the-fieldset-and-legend-elements/ (85 cases).",
                ["html5.10.3"]),
    "10.4": ("user-agent",
             "Obligations: replaced elements — embedded content sizing, image sizing, "
             "the dimension-attribute mapping, and image map hit-testing regions — "
             "mapped: html/rendering/replaced-elements/ (101 cases) and "
             "html/rendering/dimension-attributes.html.", ["html5.10.4"]),
    "10.4.1": ("user-agent", "Obligations: embedded content rendering (iframe/object/"
               "embed/video sizing and content) — mapped: html/rendering/replaced-"
               "elements/embedded-content/ (11 cases) and embedded-content-rendering-"
               "rules/ (7 cases).", ["html5.10.4"]),
    "10.4.2": ("user-agent", "Obligations: images (img/canvas sizing, the aspect-ratio "
               "rules) — mapped: html/rendering/replaced-elements/images/ (10 cases).",
               ["html5.10.4"]),
    "10.4.3": ("user-agent", "Obligations: attributes for embedded content and images "
               "(width/height presentational hints over img/embed/iframe/object/video/"
               "input-image) — mapped: html/rendering/replaced-elements/"
               "attributes-for-embedded-content-and-images/ (33 cases) and html/"
               "rendering/pixel-length-attributes.html.", ["html5.10.4"]),
    "10.4.4": ("user-agent", "Obligations: image maps rendering (the pointer-events "
               "and hit-testing regions) — mapped: named reason 'hit-testing is the "
               "interaction route; the area rendering cases live under html/semantics/"
               "embedded-content/image-maps/'.", ["html5.10.4"]),
    "10.5": ("informative", "Structural introduction to bindings (the "
             "platform-appropriate rendering guidance; the widget obligations are the "
             "child sections).", []),
    "10.5.1": ("informative", "Bindings introduction (guidance).", []),
    "10.5.2": ("user-agent", "Obligations: the button element binding (the "
               "button-layout rules) — mapped: html/rendering/widgets/button-layout/ "
               "(17 cases).", ["html5.10.5.2"]),
    "10.5.3": ("user-agent", "Obligations: the input element as a text entry widget — "
               "mapped: html/rendering/widgets/ (the text-entry cases; the "
               "Milestone 3 work sized text-like controls to the 20px control height).",
               ["html5.10.5"]),
    "10.5.4": ("user-agent", "Obligations: the input element as domain-specific widgets "
               "(date/time pickers etc. — platform widgets) — mapped: named reason "
               "'platform widgets; the native-UI obligation is recorded with the "
               "input-element cluster'.", ["html5.10.5"]),
    "10.5.5": ("user-agent", "Obligations: the input element as a range control — "
               "mapped: named reason 'range widget rendering; recorded'.",
               ["html5.10.5"]),
    "10.5.6": ("user-agent", "Obligations: the input element as a color well — mapped: "
               "named reason 'color well rendering; recorded'.", ["html5.10.5"]),
    "10.5.7": ("user-agent", "Obligations: the input element as checkbox/radio widgets "
               "— mapped: named reason 'checkbox/radio rendering; recorded'.",
               ["html5.10.5"]),
    "10.5.8": ("user-agent", "Obligations: the input element as a file upload control — "
               "mapped: named reason 'file widget rendering; recorded'.",
               ["html5.10.5"]),
    "10.5.9": ("user-agent", "Obligations: the input element as a button — mapped: "
               "html/rendering/widgets/button-layout/ (17 cases).", ["html5.10.5"]),
    "10.5.10": ("user-agent", "Obligations: the marquee element binding (the marquee "
                "movement and the overflow clipping rules) — mapped: the marquee "
                "cluster (the obsolete-rendering package: marquee-overflow, "
                "marquee-with-trusted-types pass; marquee-min-intrinsic-size "
                "reviewed-failing) — unit Lite.Tests/ObsoleteTests.cs (marquee.loop) "
                "and the marquee reftests.", ["html5.10.5.10"]),
    "10.5.11": ("user-agent", "Obligations: the meter element binding (the "
                "gauge-region rendering) — mapped: html/semantics/forms/the-meter-"
                "element/ (appearance cases).", ["html5.10.5.11"]),
    "10.5.12": ("user-agent", "Obligations: the progress element binding — mapped: "
                "html/semantics/forms/the-progress-element/ (appearance cases).",
                ["html5.10.5.12"]),
    "10.5.13": ("user-agent", "Obligations: the select element binding (the listbox "
                "rendering) — mapped: html/rendering/replaced-elements/"
                "the-select-element/ (20 cases) and html/rendering/widgets/"
                "the-select-element/ (13 cases).", ["html5.10.5.13"]),
    "10.5.14": ("user-agent", "Obligations: the textarea element binding — mapped: "
                "html/rendering/replaced-elements/the-textarea-element/ (6 cases) and "
                "html/rendering/bindings/the-textarea-element-0/ (4 cases).",
                ["html5.10.5.14"]),
    "10.5.15": ("user-agent", "Obligations: the keygen element binding — mapped: named "
                "reason 'no vendored keygen case; fixture authored with the forms "
                "package per the plan'.", ["html5.10.5.15"]),
    "10.6": ("user-agent", "Obligations: frames and framesets (the frameset/frame "
             "rendering rules) — mapped: html/rendering/non-replaced-elements/"
             "the-frameset-and-frame-elements/ (11 cases).", ["html5.10.6"]),
    "10.7": ("user-agent", "Obligations: interactive media — the focus outline, "
             "activation and the rendering of interactive content — mapped: html/"
             "rendering/ (the interactive families) and the anchor-element-focus-ring "
             "reftest (reviewed-failing on focus-ring rendering).", ["html5.10.7"]),
    "10.7.1": ("user-agent", "Obligations: links, forms and navigation rendering — "
               "mapped: html/rendering/ (the link/form families).", ["html5.10.7"]),
    "10.7.2": ("mixed", "Obligations: the title attribute tooltip — browser chrome "
               "(html5.profile.browser-chrome); the attribute itself is SS3.2.5.2.",
               ["html5.profile.browser-chrome"]),
    "10.7.3": ("user-agent", "Obligations: editing hosts (the caret/selection "
               "rendering of contenteditable) — mapped: named reason 'caret rendering; "
               "the editing packages record'.", ["html5.10.7"]),
    "10.7.4": ("user-agent", "Obligations: text rendered in native user interfaces — "
               "mapped: named reason 'platform UI; recorded'.", ["html5.10.7"]),
    "10.8": ("profile-excluded",
             "Print media rendering is outside the screen-only scope (the published 9 "
             "October decision — print is published separately as css21PrintReady); "
             "the HTML print obligations join that boundary.",
             ["html5.profile.browser-chrome"]),
    "10.9": ("user-agent", "Obligations: unstyled XML documents (the XML viewer "
             "default styles for well-formed XML without a stylesheet) — mapped: "
             "named reason 'XML viewer styling; recorded'.", ["html5.10.9"]),
    "11": ("informative", "Structural introduction to obsolete features.", []),
    "11.1": ("author", "Obsolete but conforming features (authoring; the warnings are "
             "conformance-checker material).", []),
    "11.1.1": ("author", "Warnings for obsolete but conforming features "
               "(conformance-checker material).", []),
    "11.2": ("author", "Non-conforming features (authoring; the parser tolerates them "
              "per SS8.2).", []),
    "11.3": ("user-agent",
             "Obligations: requirements for implementations — the obsolete elements' "
             "IDL surfaces and processing (applet, marquee, frames, the reflection "
             "matrix) — mapped: unit Lite.Tests/ObsoleteTests.cs (the reflection "
             "matrix incl. marquee/frameset/frame/dir/font/script.event+htmlFor) and "
             "html/obsolete/requirements-for-implementations/ (26 cases).",
             ["html5.11.3"]),
    "11.3.1": ("user-agent", "Obligations: the applet element (HTMLAppletElement "
               "interface reflection) — mapped: html/obsolete/requirements-for-"
               "implementations/ and named reason 'applet reflection cases in the "
               "obsolete family; the engine's applet IDL surface is the "
               "obsolete-element reflection package's'.", ["html5.11.3.1"]),
    "11.3.2": ("user-agent", "Obligations: the marquee element (the full marquee "
               "reflection + the movement behavior) — mapped: unit Lite.Tests/"
               "ObsoleteTests.cs (behavior/direction/scrollAmount/scrollDelay/hspace/"
               "vspace/trueSpeed/height/width/bgColor/loop) and the marquee reftests "
               "(the rendering cluster 9/17 measured).", ["html5.11.3.2"]),
    "11.3.3": ("user-agent", "Obligations: frames (frameset/frame processing: the "
               "parser's frameset modes, the frame element's nested context, the "
               "reflection) — mapped: html/rendering/non-replaced-elements/"
               "the-frameset-and-frame-elements/ (11 cases) and the parse corpus's "
               "frameset cases; unit Lite.Tests/ObsoleteTests.cs (frameset/frame "
               "reflection).", ["html5.11.3"]),
    "11.3.4": ("user-agent",
               "Obligations: other elements, attributes and APIs (the reflection "
               "matrix table: the deprecated members across elements, the dir/font "
               "elements, the body/document legacy IDL) — mapped: unit Lite.Tests/"
               "ObsoleteTests.cs and Lite.Tests/DocumentColorTests.cs and html/"
               "obsolete/requirements-for-implementations/ (26 cases).",
               ["html5.11.3"]),
    "12": ("informative", "Structural introduction to the IANA considerations (the "
           "registry registrations; the obligations live at the consuming "
           "sections).", []),
    "12.1": ("informative", "text/html registration (the HTML MIME type definition; "
             "the processing obligations are SS5.6.2/8.2).", []),
    "12.2": ("informative", "multipart/x-mixed-replace registration (the viewer "
             "obligation is SS5.6.5).", []),
    "12.3": ("informative", "application/xhtml+xml registration (the processing "
             "obligation is SS9.2).", []),
    "12.4": ("informative", "application/x-www-form-urlencoded registration (the "
             "serialization obligation is SS4.10.22.6).", []),
    "12.5": ("informative", "text/cache-manifest registration (the obligation is "
             "SS5.7).", []),
    "12.6": ("informative", "web+ scheme prefix registration (the UA-side rule is "
             "SS6.6.1.3's registerProtocolHandler validation).", []),
})

REQUIREMENTS.update({
    "html5.10": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Chapter-level entry; decomposed "
                 "to html5.10.2-10.9. Recorded as the mapped justification for its "
                 "empty test list.",
    },
    "html5.10.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligations: the UA stylesheet "
                 "and presentational hints — mapped: html/rendering/"
                 "the-css-user-agent-style-sheet-and-presentational-hints/ (5 cases) "
                 "and html/rendering/unmapped-attributes.html; the css21 track carries "
                 "the CSS-side obligations. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/rendering/the-css-user-agent-style-sheet-and-presentational-hints/pre-margin-block.html",
             "assertion": "UA stylesheet rules"},
            {"suite": "wpt", "path": "html/rendering/unmapped-attributes.html",
             "assertion": "Unmapped presentational attributes"},
        ],
    },
    "html5.10.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch, SS10.3-10.3.13). Obligations: "
                 "the non-replaced-element UA stylesheet rules — mapped: html/rendering/"
                 "non-replaced-elements/ (239 cases: the-page 33, lists 32, tables 37, "
                 "fieldset/legend 85, hr 7, flow 10, phrasing 8, form-controls 10), "
                 "html/rendering/the-details-element/ (38), html/rendering/"
                 "bidi-rendering/ (3) and unit Lite.Tests/BidiBoxModelTests.cs. Status "
                 "stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/rendering/non-replaced-elements/the-page/body-margin-1a.html",
             "assertion": "body margin UA rules"},
            {"suite": "wpt", "path": "html/rendering/non-replaced-elements/lists/li-type-supported.html",
             "assertion": "List type markers"},
        ],
    },
    "html5.10.3.12": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: the hr element "
                 "rendering — mapped: html/rendering/non-replaced-elements/"
                 "the-hr-element-0/ (7 cases). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/rendering/non-replaced-elements/the-hr-element-0/hr.html",
             "assertion": "hr UA rendering"},
        ],
    },
    "html5.10.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch, SS10.4-10.4.4). Obligations: "
                 "replaced-element rendering (embedded content, images, the "
                 "dimension-attribute hints, image maps) — mapped: html/rendering/"
                 "replaced-elements/ (101 cases), html/rendering/dimension-attributes."
                 "html and html/rendering/pixel-length-attributes.html. Status stays "
                 "untested.",
        "tests": [
            {"suite": "wpt", "path": "html/rendering/dimension-attributes.html",
             "assertion": "Dimension attribute presentational hints"},
            {"suite": "wpt", "path": "html/rendering/replaced-elements/images/img-represents-image-size-before-partially-available.html",
             "assertion": "Image sizing"},
        ],
    },
    "html5.10.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch, SS10.5-10.5.15). Obligations: "
                 "the widget bindings — button layout (mapped: html/rendering/widgets/"
                 "button-layout/ 17 cases), select (html/rendering/replaced-elements/"
                 "the-select-element/ 20 + widgets/the-select-element/ 13), textarea "
                 "(replaced-elements/the-textarea-element/ 6 + bindings/"
                 "the-textarea-element-0/ 4), meter/progress (the forms appearance "
                 "cases), text-entry sizing (the Milestone 3 control-height work), and "
                 "the named reasons recorded for the platform widgets (range/color/"
                 "file/checkbox-radio/date pickers) and keygen. Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/rendering/widgets/button-layout/computed-style.html",
             "assertion": "button layout"},
            {"suite": "wpt", "path": "html/rendering/replaced-elements/the-select-element/customizable-select/min-size-empty-001.html",
             "assertion": "select rendering"},
        ],
    },
    "html5.10.5.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: the button element "
                 "binding — mapped: html/rendering/widgets/button-layout/ (17 cases). "
                 "Status stays untested.",
    },
    "html5.10.5.10": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: the marquee binding "
                 "(movement + overflow clipping) — mapped: the obsolete-rendering "
                 "package's reftests (marquee-overflow passes; "
                 "marquee-min-intrinsic-size reviewed-failing) and unit Lite.Tests/"
                 "ObsoleteTests.cs#Marquee_LoopReflection. Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/ObsoleteTests.cs#Marquee_ReflectionDefaultsAndParsing",
             "assertion": "marquee loop reflection"},
        ],
    },
    "html5.10.5.11": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: the meter binding — "
                 "mapped: html/semantics/forms/the-meter-element/ (appearance cases). "
                 "Status stays untested.",
    },
    "html5.10.5.12": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: the progress "
                 "binding — mapped: html/semantics/forms/the-progress-element/ "
                 "(appearance cases). Status stays untested.",
    },
    "html5.10.5.13": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: the select binding "
                 "— mapped: html/rendering/replaced-elements/the-select-element/ (20 "
                 "cases) and html/rendering/widgets/the-select-element/ (13 cases). "
                 "Status stays untested.",
    },
    "html5.10.5.14": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: the textarea "
                 "binding — mapped: html/rendering/replaced-elements/the-textarea-"
                 "element/ (6 cases) and html/rendering/bindings/"
                 "the-textarea-element-0/ (4 cases). Status stays untested.",
    },
    "html5.10.5.15": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: the keygen binding "
                 "— mapped: named reason 'no vendored keygen case; fixture authored "
                 "with the forms package per the plan'. Status stays untested.",
    },
    "html5.10.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: frames and "
                 "framesets rendering — mapped: html/rendering/non-replaced-elements/"
                 "the-frameset-and-frame-elements/ (11 cases). Status stays untested.",
        "tests": [
            {"suite": "wpt", "path": "html/rendering/non-replaced-elements/the-frameset-and-frame-elements/exceed-then-not-exceed.html",
             "assertion": "frameset border rendering"},
        ],
    },
    "html5.10.7": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch, SS10.7-10.7.4). Obligations: "
                 "interactive media rendering (links/forms/navigation; the focus ring; "
                 "editing hosts) — mapped: html/rendering/ families and the "
                 "anchor-element-focus-ring reftest (reviewed-failing on focus-ring "
                 "rendering, feeding the obsolete-and-rendering package); the title "
                 "tooltip is the browser-chrome boundary (html5.profile.browser-chrome); "
                 "native-UI text — named reason 'platform UI; recorded'. Status stays "
                 "untested.",
    },
    "html5.10.8": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Print media rendering is the "
                 "published screen-only scope boundary (html5.profile.browser-chrome; "
                 "print is published separately as css21PrintReady). Recorded as the "
                 "mapped justification for its empty test list.",
    },
    "html5.10.9": {
        "notes": "Reviewed 2026-11-18 (H10 SS10 batch). Obligation: unstyled XML "
                 "documents (the XML viewer default styles) — mapped: named reason 'XML "
                 "viewer styling; recorded'. Status stays untested.",
    },
    "html5.11": {
        "notes": "Reviewed 2026-11-18 (H10 SS11 batch). Chapter-level entry; "
                 "decomposed to html5.11.3 (11.1/11.2 are authoring). Recorded as the "
                 "mapped justification for its empty test list.",
    },
    "html5.11.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS11 batch, SS11.3-11.3.4). Obligations: the "
                 "obsolete-element implementation requirements (the reflection matrix "
                 "and processing) — mapped: unit Lite.Tests/ObsoleteTests.cs (the "
                 "marquee/frameset/frame/dir/font/script reflection matrix), Lite.Tests/"
                 "DocumentColorTests.cs (the body/document legacy IDL) and html/obsolete/"
                 "requirements-for-implementations/ (26 cases). Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/ObsoleteTests.cs#Marquee_ReflectionDefaultsAndParsing",
             "assertion": "Obsolete reflection matrix"},
            {"suite": "wpt", "path": "html/obsolete/requirements-for-implementations/other-elements-attributes-and-apis/document-color-01.html",
             "assertion": "Obsolete reflection surface"},
        ],
    },
    "html5.11.3.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS11 batch). Obligation: the applet element "
                 "interface — mapped: html/obsolete/requirements-for-implementations/ "
                 "(the applet cases) — the applet IDL surface joins the "
                 "obsolete-element reflection package. Status stays untested.",
    },
    "html5.11.3.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS11 batch). Obligation: the marquee "
                 "element (reflection + movement) — mapped: unit Lite.Tests/"
                 "ObsoleteTests.cs#Marquee_LoopReflection and the marquee reftest "
                 "cluster (9/17 measured; marquee-min-intrinsic-size reviewed-failing). "
                 "Status stays untested.",
        "tests": [
            {"suite": "unit", "path": "Lite.Tests/ObsoleteTests.cs#Marquee_ReflectionDefaultsAndParsing",
             "assertion": "marquee reflection"},
        ],
    },
    "html5.12": {
        "notes": "Reviewed 2026-11-18 (H10 SS12 batch). Chapter-level entry; the IANA "
                 "registrations are registry text whose UA-side obligations live at the "
                 "consuming sections (SS5.6, 9.2, 4.10.22.6, 5.7, 6.6.1.3). Recorded as "
                 "the mapped justification for its empty test list.",
    },
    "html5.12.1": {
        "notes": "Reviewed 2026-11-18 (H10 SS12 batch). text/html registration — "
                 "registry text; the processing obligations are SS5.6.2/8.2 (mapped "
                 "there). Recorded as the mapped justification for its empty test "
                 "list.",
    },
    "html5.12.2": {
        "notes": "Reviewed 2026-11-18 (H10 SS12 batch). multipart/x-mixed-replace "
                 "registration — registry text; the viewer obligation is SS5.6.5 (named "
                 "reason recorded there). Recorded as the mapped justification for its "
                 "empty test list.",
    },
    "html5.12.3": {
        "notes": "Reviewed 2026-11-18 (H10 SS12 batch). application/xhtml+xml "
                 "registration — registry text; the processing obligation is SS9.2 "
                 "(mapped there). Recorded as the mapped justification for its empty "
                 "test list.",
    },
    "html5.12.4": {
        "notes": "Reviewed 2026-11-18 (H10 SS12 batch). "
                 "application/x-www-form-urlencoded registration — registry text; the "
                 "serialization obligation is SS4.10.22.6 (mapped there). Recorded as "
                 "the mapped justification for its empty test list.",
    },
    "html5.12.5": {
        "notes": "Reviewed 2026-11-18 (H10 SS12 batch). text/cache-manifest "
                 "registration — registry text; the obligation is SS5.7 (mapped there). "
                 "Recorded as the mapped justification for its empty test list.",
    },
    "html5.12.6": {
        "notes": "Reviewed 2026-11-18 (H10 SS12 batch). web+ scheme prefix registration "
                 "— registry text; the UA-side rule is SS6.6.1.3's "
                 "registerProtocolHandler validation (mapped there). Recorded as the "
                 "mapped justification for its empty test list.",
    },
})


# ---------------------------------------------------------------------------
# Batch 13 — chapter 1 (Introduction), reviewed 2026-11-18
# ---------------------------------------------------------------------------
SECTIONS_REVIEW.update({
    "1": ("informative", "Chapter 1 is the Recommendation's introduction; it states no "
          "independently testable user-agent requirement.", []),
    "1.1": ("informative", "Background (history of HTML; tutorial context).", []),
    "1.2": ("informative", "Audience (who the specification addresses).", []),
    "1.3": ("informative", "Scope (what the specification covers and does not).", []),
    "1.4": ("informative", "History (draft history).", []),
    "1.5": ("informative", "Design notes (rationale; tutorial).", []),
    "1.5.1": ("informative", "Serializability of script execution (design rationale; the "
              "normative surface is SS6.1's event loop).", []),
    "1.5.2": ("informative", "Compliance with other specifications (design guidance on "
              "willful violations; the specific ones carry their clauses).", []),
    "1.5.3": ("informative", "Extensibility (design guidance; the normative rules are "
              "SS2.2.3).", []),
    "1.6": ("informative", "HTML vs XHTML (tutorial comparison; the normative rules are "
            "SS8/9).", []),
    "1.7": ("informative", "Structure of this specification (reading guide).", []),
    "1.7.1": ("informative", "How to read this specification.", []),
    "1.7.2": ("informative", "Typographic conventions.", []),
    "1.8": ("informative", "Privacy concerns (design guidance; the specific privacy "
            "obligations carry their clauses).", []),
    "1.9": ("informative", "A quick introduction to HTML (tutorial).", []),
    "1.9.1": ("informative", "Writing secure applications with HTML (author guidance).", []),
    "1.9.2": ("informative", "Common pitfalls to avoid when using the scripting APIs "
              "(author guidance).", []),
    "1.9.3": ("author", "How to catch mistakes when writing HTML: validators and "
              "conformance checkers (conformance-checker material; Lite's profile work "
              "is checker-side material).", []),
    "1.10": ("author", "Conformance requirements for authors (the author-facing "
             "restrictions summaries).", []),
    "1.10.1": ("author", "Presentational markup (author guidance).", []),
    "1.10.2": ("author", "Syntax errors (author guidance).", []),
    "1.10.3": ("author", "Restrictions on content models and on attribute values "
               "(author guidance).", []),
    "1.11": ("informative", "Suggested reading.", []),
})

SECTIONS_REVIEW.update({
    "4": ("informative",
          "Chapter heading for The elements of HTML; the per-element obligations are "
          "SS4.1-4.14 (mapped to their per-section requirements).", []),
    "8.2.4": ("user-agent",
              "Obligations: tokenization — the tokenizer state machine (68 states) and "
              "its error reporting; the machine evidence is the tokenizer corpus (7,052 "
              "decided cases at the html5-tokenizer gate).", ["html5.8.2"]),
})


def review_column(classification, rationale, req_ids):
    if classification == "unreviewed":
        return "unreviewed"
    if classification == "authoring":
        return "author"
    if classification == "informative":
        return "informative"
    if classification == "optional":
        return "optional"
    if classification == "mixed":
        return "mixed"
    if classification == "profile-excluded":
        low = rationale.lower()
        if "chrome" in low or "print" in low or "platform mapping" in low:
            return "browser-chrome"
        return "scope-excluded"
    # user-agent: "reviewed: N obligations — summary"
    count = 0
    text = rationale
    marker = "Obligations:"
    if marker in text:
        after = text.split(marker, 1)[1]
        depth = 0
        for ch in after:
            if ch == "(":
                depth += 1
            elif ch == ")":
                if depth == 0:
                    break
                depth -= 1
            elif depth == 0 and ch == ";":
                count += 1
        count += 1 if after.strip().rstrip(";") else 0
        # summary = the first obligation's own text
        first = after.split(";", 1)[0]
        first = first.split(". ", 1)[0] if ". " in first[:120] else first
        summary = first.strip().strip("(").strip()
        summary = summary.split(")", 1)[1].strip() if summary.startswith(("1", "2", "3", "4", "5", "6", "7", "8", "9")) and ")" in summary[:6] else summary
        if len(summary) > 140:
            summary = summary[:137] + "..."
    else:
        summary = text.split(". ", 1)[0]
        if len(summary) > 140:
            summary = summary[:137] + "..."
    mapped = f" -> {req_ids[0]}" if req_ids else ""
    return f"reviewed: {count} obligations — {summary.strip()}{mapped}"


def load_json(path, sig=False):
    raw = path.read_bytes()  # keep the original bytes (BOM included) for byte-exact rewrites
    body = raw[3:] if raw[:3] == b"\xef\xbb\xbf" else raw
    return json.loads(body.decode("utf-8")), raw


def detect_eol(raw):
    return "\r\n" if b"\r\n" in raw[:4096] else "\n"


def dump_json(obj, raw):
    bom = b"\xef\xbb\xbf" if raw[:3] == b"\xef\xbb\xbf" else b""
    eol = detect_eol(raw)
    text = json.dumps(obj, ensure_ascii=False, indent=2) + "\n"
    if eol == "\r\n":
        text = text.replace("\n", "\r\n")
    return bom + text.encode("utf-8")


def validate_sections(sections, requirements):
    errors = []
    req_applicability = {r["id"]: r.get("applicability") for r in requirements}
    for section in sections:
        clause = section["clause"]
        classification = section["classification"]
        if classification not in VALID_CLASSIFICATIONS:
            errors.append(f"Invalid classification: {clause}")
        if classification == "unreviewed":
            continue
        if not section.get("rationale", "").strip():
            errors.append(f"Reviewed section needs a rationale: {clause}")
        ids = section.get("requirementIds")
        if not isinstance(ids, list):
            errors.append(f"Section needs requirementIds: {clause}")
            continue
        if classification in ("user-agent", "mixed", "profile-excluded") and not ids:
            errors.append(f"Section needs mapped requirements: {clause}")
        for req_id in ids:
            if req_id not in req_applicability:
                errors.append(f"Unknown requirement in section {clause}: {req_id}")
            elif classification == "profile-excluded" and req_applicability[req_id] != "excluded":
                errors.append(f"Excluded section references non-excluded requirement: {clause}")
    return errors


def apply_sections():
    data, raw = load_json(SECTIONS)
    sections = data["sections"]
    by_clause = {s["clause"]: s for s in sections}
    profile, praw = load_json(PROFILE)
    requirements = [r for r in profile["requirements"] if r["id"].startswith("html5.")]
    # requirements this review adds (html5.<clause> entries keyed to the index)
    section_lookup = {s["clause"]: s for s in sections}
    existing_ids = {r["id"] for r in requirements}
    for req_id, update in REQUIREMENTS.items():
        if req_id.startswith("html5.") and req_id not in existing_ids:
            clause = req_id[len("html5."):]
            if clause in section_lookup:
                requirements.append({"id": req_id,
                                     "applicability": update.get("applicability", "included")})
    changed = []
    for clause, decision in SECTIONS_REVIEW.items():
        classification, rationale, req_ids = decision
        if classification == "author":  # protocol alias; machine enum value is authoring
            classification = "authoring"
        section = by_clause.get(clause)
        if section is None:
            raise SystemExit(f"Unknown clause in review data: {clause}")
        if all(section.get(k) == v for k, v in (
                ("classification", classification), ("rationale", rationale),
                ("requirementIds", req_ids))):
            continue
        section["classification"] = classification
        section["rationale"] = rationale
        section["requirementIds"] = list(req_ids)
        changed.append(clause)
    errors = validate_sections(sections, requirements)
    if errors:
        raise SystemExit("Validation failed:\n" + "\n".join(errors))
    if changed:
        SECTIONS.write_bytes(dump_json(data, raw))
    return sections, changed


def apply_backlog(sections):
    by_clause = {s["clause"]: s for s in sections}
    raw = BACKLOG.read_bytes()
    bom = b"\xef\xbb\xbf" if raw[:3] == b"\xef\xbb\xbf" else b""
    eol = "\r\n" if b"\r\n" in raw[:4096] else "\n"
    text = raw.decode("utf-8-sig").replace("\r\n", "\n")
    lines = text.split("\n")
    if lines and lines[-1] == "":
        lines.pop()
    out, changed = [], 0
    for line in lines:
        if line.startswith("| ") and not line.startswith("| Section") and line.count(" | ") >= 2:
            body = line[:-1].rstrip() if line.endswith("|") else line
            cells = body.split(" | ")
            clause = cells[0][2:]
            section = by_clause.get(clause)
            if section is not None:
                column = review_column(section["classification"], section["rationale"],
                                       section.get("requirementIds", []))
                if cells[-1] != column:
                    changed += 1
                cells[-1] = column
                line = " | ".join(cells) + " |"
        out.append(line)
    body = ("\n".join(out) + "\n").encode("utf-8")
    if eol == "\r\n":
        body = body.replace(b"\n", b"\r\n")
    BACKLOG.write_bytes(bom + body)
    return changed


def apply_profile():
    profile, raw = load_json(PROFILE)
    requirements = profile["requirements"]
    changed = []
    by_id = {r["id"]: r for r in requirements}
    section_index = {s["clause"]: s for s in load_json(SECTIONS)[0]["sections"]}
    # new requirements: html5.<section> entries keyed to the section index
    additions = []
    for req_id, update in REQUIREMENTS.items():
        if req_id in by_id or not req_id.startswith("html5."):
            continue
        clause = req_id[len("html5."):]
        section = section_index.get(clause)
        if section is None:
            raise SystemExit(f"New requirement {req_id} does not name a REC section clause")
        if update.get("clause") != clause or update.get("url") != section["url"]:
            raise SystemExit(f"New requirement {req_id} must carry the section index clause/url")
        additions.append((req_id, update))
    if additions:
        first_non_html5 = next((i for i, r in enumerate(requirements)
                                if not r["id"].startswith("html5.")), len(requirements))
        for offset, (req_id, update) in enumerate(additions):
            ordered = {"id": req_id, "specification": "html5"}
            for key in ("clause", "url", "title", "applicability", "status", "tests",
                        "implementationAreas", "notes"):
                if key in update:
                    ordered[key] = update[key]
            # schema-required defaults
            ordered.setdefault("applicability", "included")
            ordered.setdefault("status", "untested")
            ordered.setdefault("tests", [])
            ordered.setdefault("implementationAreas", [])
            ordered.setdefault("notes", "")
            requirements.insert(first_non_html5 + offset, ordered)
            by_id[req_id] = requirements[first_non_html5 + offset]
            changed.append(req_id)
    for requirement in requirements:
        update = REQUIREMENTS.get(requirement["id"])
        if update is None or not requirement["id"].startswith("html5."):
            continue
        if all(requirement.get(k) == v for k, v in update.items()):
            continue
        for key, value in update.items():
            requirement[key] = value
        # keep key order stable: rebuild in the profile's original order
        ordered = {k: requirement[k] for k in list(requirement)}
        requirement.clear()
        requirement.update(ordered)
        if requirement["id"] not in changed:
            changed.append(requirement["id"])
    if changed:
        PROFILE.write_bytes(dump_json(profile, raw))
    return changed


def main():
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="validate only; write nothing")
    parser.add_argument("--apply", action="store_true", help="apply the review data")
    args = parser.parse_args()
    if not (args.check or args.apply):
        parser.error("pass --check or --apply")
    # validate the data tables themselves against the current files
    data, _ = load_json(SECTIONS)
    profile, _ = load_json(PROFILE)
    by_clause = {s["clause"]: s for s in data["sections"]}
    unknown = [c for c in SECTIONS_REVIEW if c not in by_clause]
    if unknown:
        raise SystemExit(f"Unknown clauses: {unknown}")
    req_ids = {r["id"] for r in profile["requirements"]}
    section_index = {s["clause"]: s for s in data["sections"]}
    for req_id in REQUIREMENTS:
        if req_id.startswith("html5.") and req_id not in req_ids:
            clause = req_id[len("html5."):]
            if clause not in section_index:
                raise SystemExit(f"Unknown profile requirements: [{req_id}]")
    for req_id, update in REQUIREMENTS.items():
        if not req_id.startswith("html5."):
            raise SystemExit(f"Refusing to write non-html5 requirement: {req_id}")
    if args.check:
        print(f"data OK: {len(SECTIONS_REVIEW)} section decisions, {len(REQUIREMENTS)} requirement updates")
        return
    sections, changed_sections = apply_sections()
    changed_rows = apply_backlog(sections)
    changed_reqs = apply_profile()
    print(f"sections updated: {len(changed_sections)} {changed_sections[:12]}")
    print(f"backlog rows updated: {changed_rows}")
    print(f"requirements updated: {len(changed_reqs)} {changed_reqs[:12]}")


if __name__ == "__main__":
    main()
