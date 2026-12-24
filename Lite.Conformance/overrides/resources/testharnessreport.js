/* Lite conformance harness hook. Shadows WPT's stock testharnessreport.js: when the
 * harness completes, serialize all results and hand them to the host via __lite_report,
 * which WptRunner registers on the QuickJS engine before page scripts run. */
/* No results table: testharness.js draws one row per subtest before it calls the hook below,
 * and nobody reads it here. On a page with thousands of subtests drawing it cost more than
 * running them. wptrunner's own testharnessreport.js turns it off the same way. */
setup({ output: false });

add_completion_callback(function (tests, harness_status) {
  var results = [];
  for (var i = 0; i < tests.length; i++) {
    results.push({
      name: tests[i].name,
      status: tests[i].status,
      message: tests[i].message || null
    });
  }
  var payload = JSON.stringify({
    status: harness_status.status,
    message: harness_status.message || null,
    tests: results
  });
  if (typeof __lite_report === 'function') {
    __lite_report(payload);
  } else if (typeof console !== 'undefined') {
    console.log('LITE-REPORT ' + payload);
  }
});
