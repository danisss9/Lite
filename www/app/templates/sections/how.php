<?php
/** @var array $c */
?>
<section class="section section-alt" id="how" aria-labelledby="how-title">
  <div class="container">
    <header class="section-head">
      <p class="eyebrow">How it works</p>
      <h2 id="how-title">From a URL to pixels in a native window</h2>
      <p class="section-lede">
        Each stage is a plain C# class you can open and read. A visual fix in one stage can expose
        a mismatch in another, so they are tested together.
      </p>
    </header>

    <ol class="pipeline">
      <?php foreach ($c['steps'] as $i => [$tag, $title, $text]): ?>
      <li class="card step">
        <div class="step-head">
          <span class="step-index" aria-hidden="true">0<?= $i + 1 ?></span>
          <span class="step-tag"><?= e($tag) ?></span>
        </div>
        <h3><?= e($title) ?></h3>
        <p><?= e($text) ?></p>
      </li>
      <?php endforeach; ?>
    </ol>

    <div class="card targets">
      <div class="targets-head">
        <div>
          <h3>Scripts close the loop</h3>
          <p>JavaScript runs in QuickJS. DOM mutations and events invalidate style and layout, and Lite repaints.</p>
        </div>
        <ul class="chips" aria-label="Built with">
          <?php foreach ($c['stack'] as $part): ?>
          <li class="chip"><?= e($part) ?></li>
          <?php endforeach; ?>
        </ul>
      </div>
      <pre class="code-block"><code><?= code($c['pipeline'], 'text') ?></code></pre>
    </div>
  </div>
</section>
