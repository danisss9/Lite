<?php
/** @var array $c */
?>
<section class="stats" aria-label="Results at a glance">
  <div class="container">
    <dl class="stats-grid">
      <?php foreach ($c['stats'] as [$value, $label, $source]): ?>
      <div class="card stat">
        <dt><?= e($label) ?></dt>
        <dd class="stat-value"><?= e($value) ?></dd>
        <?php if ($source !== ''): ?>
        <dd class="stat-source"><?= e($source) ?></dd>
        <?php endif; ?>
      </div>
      <?php endforeach; ?>
    </dl>
  </div>
</section>
