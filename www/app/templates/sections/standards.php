<?php
/** @var array $c */

/**
 * A pass-rate bar. Sized with SVG attributes rather than inline styles, so
 * the strict style-src CSP holds.
 */
$meter = static function (Conformance $r, string $class = ''): string {
    return '<svg class="' . e(trim('meter ' . $class)) . '" width="100%" height="8" aria-hidden="true" focusable="false">'
        . '<rect class="meter-track" width="100%" height="8" rx="4"/>'
        . '<rect class="meter-fill" width="' . e($r->width) . '" height="8" rx="4"/>'
        . '</svg>';
};
?>
<section class="section" id="standards" aria-labelledby="standards-title">
  <div class="container">
    <header class="section-head">
      <p class="eyebrow">Standards</p>
      <h2 id="standards-title">Measured, not claimed</h2>
      <p class="section-lede">
        Lite tracks three standards with published evidence. Every number below comes from the upstream
        test suites, pinned in the repository and run by its own conformance harness.
      </p>
    </header>

    <ul class="standards-grid">
      <?php foreach ($c['standards'] as $track): ?>
      <?php $main = $track['main']; ?>
      <?php $done = (bool) $track['done']; ?>
      <li class="card track<?= $done ? ' track-done' : '' ?>">
        <div class="track-head">
          <h3><?= e($track['name']) ?></h3>
          <span class="badge<?= $done ? ' badge-done' : '' ?>">
            <?= $done ? icon('check') : '' ?><?= e($track['status']) ?>
          </span>
        </div>

        <p class="track-rate"><?= e($main->label) ?></p>
        <p class="track-suite"><?= e($main->suite) ?> · <?= e($main->counts) ?></p>
        <?= $meter($main, $done ? 'meter-done' : '') ?>

        <?php foreach ($track['more'] as $more): ?>
        <div class="track-more">
          <p><span><?= e($more->suite) ?></span><span><?= e($more->counts) ?> · <?= e($more->label) ?></span></p>
          <?= $meter($more, $done ? 'meter-sm meter-done' : 'meter-sm') ?>
        </div>
        <?php endforeach; ?>

        <p class="track-text"><?= e($track['text']) ?></p>
        <a class="card-link" href="<?= e($main->url) ?>"><span>Read the evidence</span><?= icon('arrow') ?></a>
      </li>
      <?php endforeach; ?>
    </ul>

    <p class="footnote">
      Acid1 and Acid2 render checks are gated in CI too. Curated green tests protect existing behaviour; they do not by
      themselves establish complete conformance. See the
      <a href="<?= e(Site::repo('docs/conformance-status.md')) ?>">conformance status</a> for scope and exclusions.
    </p>
  </div>
</section>
