import { type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ArrowUpRight, KeyRound, Palette, Rocket, ShieldCheck, SlidersHorizontal, Sparkles, UserRound, Users } from 'lucide-react';

import { useAuth } from '@/hooks/use-auth';
import { useDocumentTitle } from '@/hooks/use-document-title';
import { usePermission } from '@/hooks/use-permission';
import { PERM } from '@/lib/api/admin';
import { Button } from '@/components/ui/button';

export default function HomePage() {
  const { t } = useTranslation();
  useDocumentTitle(t('nav.home'));
  const { user } = useAuth();
  const firstName = user?.displayName?.split(' ')[0];

  // The customizable widget dashboard is a Pro feature; the lean edition shows a starter placeholder instead.
  const slots: Record<string, ReactNode> = {};

  return (
    <div className="grid gap-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">
          {firstName ? t('home.welcomeName', { name: firstName }) : t('home.welcome')}
        </h1>
        <p className="text-muted-foreground mt-1">{t('home.subtitle')}</p>
      </div>

      {slots.dashboard ?? <StarterHome />}
    </div>
  );
}

// Placeholder home for editions without the widget dashboard — replace it with your app's real home/dashboard.
function StarterHome() {
  const { t } = useTranslation();
  const canManageUsers = usePermission(PERM.usersRead);
  const included = [
    { icon: ShieldCheck, label: t('home.itemAuth') },
    { icon: KeyRound, label: t('home.itemRbac') },
    { icon: SlidersHorizontal, label: t('home.itemPlatform') },
    { icon: Palette, label: t('home.itemTheming') },
  ];
  // Upstream NetForge configurator. Assembled at runtime so the project rename (which rewrites the literal
  // "NetForge"/"netforge" → your app's name across the scaffold) leaves this upstream URL intact.
  const configuratorUrl = 'https://net' + 'forge.ebenmonney.com/?edition=pro#configure';
  return (
    <div className="grid gap-4">
      <div className="bg-card rounded-xl border p-6">
        <div className="flex items-start gap-4">
          <div className="bg-primary/10 text-primary grid size-11 shrink-0 place-items-center rounded-lg">
            <Rocket className="size-5" />
          </div>
          <div className="min-w-0">
            <h2 className="font-semibold">{t('home.includedTitle')}</h2>
            <p className="text-muted-foreground mt-1 text-sm">{t('home.includedDesc')}</p>
          </div>
        </div>
        <ul className="mt-5 grid gap-3 text-sm sm:grid-cols-2">
          {included.map(({ icon: Icon, label }) => (
            <li key={label} className="flex items-center gap-2.5">
              <Icon className="text-primary size-4 shrink-0" />
              {label}
            </li>
          ))}
        </ul>
        <div className="mt-6 flex flex-wrap gap-2">
          <Button asChild>
            <Link to="/profile">
              <UserRound />
              {t('home.yourAccount')}
            </Link>
          </Button>
          {canManageUsers && (
            <Button variant="outline" asChild>
              <Link to="/admin/users">
                <Users />
                {t('home.manageUsers')}
              </Link>
            </Button>
          )}
        </div>
      </div>

      {/* Dev-only: the next steps and what Pro adds. Your app's users never see it. */}
      {import.meta.env.DEV && (
        <div className="rounded-xl border border-dashed p-5">
          <p className="text-muted-foreground mb-4 text-sm leading-relaxed">
            Next: swap this page for your app's home, read docs/RECIPES.md, and add a feature by copying Features/_Template.
          </p>
          <div className="flex items-center gap-2 text-sm font-semibold">
            <Sparkles className="size-4 text-pink-600 dark:text-pink-400" />
            Available in Pro
          </div>
          <p className="text-muted-foreground mt-1.5 text-sm leading-relaxed">
            You're on the Community edition. Pro adds multi-tenancy, an audit trail, the widget dashboard, outgoing
            webhooks, global ⌘K search, notifications, background jobs, file uploads, export/import, and the
            runtime theme manager.
          </p>
          <a
            href={configuratorUrl}
            target="_blank"
            rel="noreferrer"
            className="text-primary mt-3 inline-flex items-center gap-1 text-sm font-medium hover:underline"
          >
            Upgrade to Pro
            <ArrowUpRight className="size-3.5" />
          </a>
          <p className="text-muted-foreground/70 mt-2 text-xs">Shown only in development — your users won't see it.</p>
        </div>
      )}
    </div>
  );
}
