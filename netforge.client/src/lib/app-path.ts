/**
 * The value if it is a path in this app ("/orders/12"), else null. The server's `AuthUrls.AppPath` has the same rule.
 * Browsers read "//host" and "/\host" as another site, and skip control characters on the way.
 */
export function appPath(value: string | null | undefined): string | null {
  return value && /^\/(?![/\\])\P{Cc}*$/u.test(value) ? value : null;
}
