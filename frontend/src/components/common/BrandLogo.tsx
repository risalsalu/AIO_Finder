import React from 'react';
import { COMPANY_META, type CompanySlug } from '../../lib/companies';

interface BrandLogoProps {
  company?: CompanySlug | null;
  compact?: boolean;
}

const BrandLogo: React.FC<BrandLogoProps> = ({ company, compact = false }) => {
  const title = company ? COMPANY_META[company].short : 'AIO Finder';
  const subtitle = company ? COMPANY_META[company].name : 'Multi-Company CRM';

  return (
    <div className="flex items-center gap-3 min-w-0">
      <div className="h-10 w-10 shrink-0 rounded-xl bg-primary text-primary-foreground flex items-center justify-center shadow-sm">
        <svg viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <rect x="3" y="3" width="8" height="8" rx="2" />
          <rect x="13" y="3" width="8" height="8" rx="2" />
          <rect x="3" y="13" width="8" height="8" rx="2" />
          <path d="M17 13v8M13 17h8" />
        </svg>
      </div>
      {!compact && (
        <div className="min-w-0">
          <div className="text-base font-bold tracking-tight text-foreground truncate">{title}</div>
          <div className="text-[11px] font-medium text-muted-foreground truncate">{subtitle}</div>
        </div>
      )}
    </div>
  );
};

export default BrandLogo;
