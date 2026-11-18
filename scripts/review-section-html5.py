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
    req_ids = {r["id"] for r in requirements}
    for req_id, update in REQUIREMENTS.items():
        if req_id not in req_ids:
            raise SystemExit(f"Unknown profile requirement: {req_id}")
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
    unknown = [r for r in REQUIREMENTS if r not in req_ids]
    if unknown:
        raise SystemExit(f"Unknown profile requirements: {unknown}")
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
