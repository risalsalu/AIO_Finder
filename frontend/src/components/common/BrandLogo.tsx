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
      <div className="h-10 w-10 shrink-0 rounded-xl overflow-hidden bg-slate-950 border border-border/60 flex items-center justify-center shadow-sm">
        <img
          src={company ? `/brand-${company}.svg` : "/brand-aio.svg"}
          alt={title}
          className="h-full w-full object-cover"
        />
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
