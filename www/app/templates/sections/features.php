<?php
/** @var array $c  feature texts are trusted HTML from content.php */
?>
<section class="section" id="features" aria-labelledby="features-title">
  <div class="container">
    <header class="section-head">
      <p class="eyebrow">Why Lite</p>
      <h2 id="features-title">A browser engine you can read end to end</h2>
      <p class="section-lede">
        Lite is a small managed rendering stack: parsing, styling, layout, painting and scripting,
        in one C# codebase you can step through in a debugger.
      </p>
    </header>
    <ul class="feature-grid">
      <?php foreach ($c['features'] as [$iconName, $title, $html]): ?>
      <li class="card feature">
        <span class="feature-icon"><?= icon($iconName) ?></span>
        <h3><?= e($title) ?></h3>
        <p><?= $html ?></p>
      </li>
      <?php endforeach; ?>
    </ul>
  </div>
</section>
