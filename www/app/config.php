<?php

declare(strict_types=1);

/** Site-wide settings. Bump VERSION on each Lite release. */
final class Site
{
    public const string URL = 'https://liteengine.dev';
    public const string NAME = 'Lite';
    public const string VERSION = '0.4.0';
    public const string AUTHOR = 'Dani Santos';
    public const string EMAIL = 'info@liteengine.dev';

    public const string REPO = 'https://github.com/danisss9/Lite';
    public const string PACKAGE = 'danisss9.Lite';
    public const string NUGET = 'https://www.nuget.org/packages/danisss9.Lite';

    /** A file or folder in the repository on GitHub, e.g. repo('docs/es2020-conformance.md'). */
    public static function repo(string $path = ''): string
    {
        if ($path === '') {
            return self::REPO;
        }
        $kind = str_ends_with($path, '/') ? 'tree' : 'blob';

        return self::REPO . "/{$kind}/main/" . rtrim($path, '/');
    }
}
