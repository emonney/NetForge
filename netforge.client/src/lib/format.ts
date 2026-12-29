import i18n from 'i18next';

/** Compact relative time for "last seen" labels, in the app's language. Falls back to a locale date past ~30 days. */
export function timeAgo(iso: string): string {
  const then = new Date(iso).getTime();
  if (Number.isNaN(then)) return '';

  const ago = new Intl.RelativeTimeFormat(i18n.language, { numeric: 'auto', style: 'narrow' });
  const seconds = Math.round((Date.now() - then) / 1000);
  if (seconds < 60) return ago.format(0, 'second');
  const minutes = Math.round(seconds / 60);
  if (minutes < 60) return ago.format(-minutes, 'minute');
  const hours = Math.round(minutes / 60);
  if (hours < 24) return ago.format(-hours, 'hour');
  const days = Math.round(hours / 24);
  if (days < 30) return ago.format(-days, 'day');
  return new Date(iso).toLocaleDateString();
}
