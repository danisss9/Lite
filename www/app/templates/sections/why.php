<?php
/** @var array $c  advantage texts are trusted HTML from content.php */

$why = $c['why'];
$marks = ['good' => ['check', 'Advantage'], 'bad' => ['close', 'Drawback'], 'mixed' => ['minus', 'Trade-off']];
?>
<section class="section section-alt" id="why" aria-labelledby="why-title">
  <div class="container">
    <header class="section-head">
      <p class="eyebrow">Why Lite</p>
      <h2 id="why-title">HTML for your app, without shipping a browser</h2>
      <p class="section-lede">
        Most ways to put a web UI in a desktop app start by embedding a browser engine. Lite is the engine:
        small, open and the same everywhere it runs.
      </p>
    </header>

    <ul class="feature-grid">
      <?php foreach ($why['advantages'] as [$iconName, $title, $html]): ?>
      <li class="card feature">
        <span class="feature-icon"><?= icon($iconName) ?></span>
        <h3><?= e($title) ?></h3>
        <p><?= $html ?></p>
      </li>
      <?php endforeach; ?>
    </ul>

    <h3 class="compare-title" id="compare-title">How Lite compares</h3>
    <div class="card compare-wrap" role="region" aria-labelledby="compare-title" tabindex="0">
      <table class="compare">
        <thead>
          <tr>
            <td></td>
            <?php foreach ($why['columns'] as $i => $column): ?>
            <th scope="col"<?= $i === 0 ? ' class="is-lite"' : '' ?>><?= e($column) ?></th>
            <?php endforeach; ?>
          </tr>
        </thead>
        <tbody>
          <?php foreach ($why['rows'] as [$label, $cells]): ?>
          <tr>
            <th scope="row"><?= e($label) ?></th>
            <?php foreach ($cells as $i => [$state, $text]): ?>
            <td<?= $i === 0 ? ' class="is-lite"' : '' ?>>
              <span class="cmp<?= $state !== '' ? ' cmp-' . e($state) : '' ?>">
                <?php if (isset($marks[$state])): ?><?= icon($marks[$state][0], $marks[$state][1]) ?><?php endif; ?>
                <span><?= e($text) ?></span>
              </span>
            </td>
            <?php endforeach; ?>
          </tr>
          <?php endforeach; ?>
        </tbody>
      </table>
    </div>

    <h3 class="compare-title">Other lightweight engines</h3>
    <ul class="others-grid">
      <?php foreach ($why['others'] as [$name, $text]): ?>
      <li class="card other">
        <h4><?= e($name) ?></h4>
        <p><?= e($text) ?></p>
      </li>
      <?php endforeach; ?>
    </ul>

    <p class="footnote">
      Sizes are approximate and vary by version and platform. Lite’s figure is a Release build for win-x64,
      including SkiaSharp and QuickJS. Lite trades breadth for size: it covers a practical subset of the web
      platform, so it fits interfaces you control rather than arbitrary websites.
    </p>
  </div>
</section>
