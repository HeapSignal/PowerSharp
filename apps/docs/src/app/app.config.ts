import { LocationStrategy, TrailingSlashPathLocationStrategy } from '@angular/common';
import { type ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideClientHydration } from '@angular/platform-browser';
import { provideRouter, withComponentInputBinding, withInMemoryScrolling, withNavigationErrorHandler } from '@angular/router';
import { routes } from './app.routes';
import { Content } from './content';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideAppInitializer(() => inject(Content).start()),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withInMemoryScrolling({ anchorScrolling: 'enabled', scrollPositionRestoration: 'enabled' }),
      // The content could not be fetched: let the browser open the page itself.
      withNavigationErrorHandler(error => { if (typeof location !== 'undefined') location.assign(error.url.replace(/^\//, '')); }),
    ),
    // Every page is a folder with an index.html, which GitHub Pages serves at the address with the slash.
    { provide: LocationStrategy, useClass: TrailingSlashPathLocationStrategy },
    provideClientHydration(),
  ],
};
