import { Toaster as Sonner, type ToasterProps } from 'sonner';
import { useTranslation } from 'react-i18next';
import { useTheme } from '@/components/theme-provider';

// Sonner toaster wired to NetForge's ThemeProvider (not next-themes).
export function Toaster(props: ToasterProps) {
  const { theme } = useTheme();
  const { t } = useTranslation();

  return (
    <Sonner
      theme={theme as ToasterProps['theme']}
      className="toaster group"
      richColors
      containerAriaLabel={t('notifications.title')}
      {...props}
    />
  );
}
