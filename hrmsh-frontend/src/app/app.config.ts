import { ApplicationConfig, ErrorHandler, LOCALE_ID } from '@angular/core';
import { registerLocaleData } from '@angular/common';
import localeSq from '@angular/common/locales/sq';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';

import { routes } from './app.routes';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { AppErrorHandler } from './core/app-error-handler';
import { storedLocale } from './core/i18n/i18n.service';

registerLocaleData(localeSq, 'sq');

export const appConfig: ApplicationConfig = {
  providers: [
    provideRouter(routes),
    { provide: ErrorHandler, useClass: AppErrorHandler },
    provideHttpClient(withInterceptors([authInterceptor])),
    // Dates, numbers and currency follow the chosen language (Albanian by default).
    { provide: LOCALE_ID, useFactory: storedLocale },
  ],
};
