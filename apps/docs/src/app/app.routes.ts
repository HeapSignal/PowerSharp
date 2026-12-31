import { inject } from '@angular/core';
import type { ActivatedRouteSnapshot, Routes } from '@angular/router';
import { Content, type FrontData, type ListData, type PageData, type PlayData } from './content';
import { Front } from './front';
import { Page } from './page';

const fileOf = (route: ActivatedRouteSnapshot) => route.url.map(segment => segment.path).filter(part => part !== '').join('/') + '.json';

/** Undefined for an address without a page. */
async function page(route: ActivatedRouteSnapshot): Promise<{ page: PageData; list?: ListData } | undefined> {
  const content = inject(Content);
  const found = await content.read<PageData>(fileOf(route));
  return found && { page: found, list: found.list === undefined ? undefined : await content.read<ListData>(`lists/${found.list}.json`) };
}

/** The pages of the playground. Their code is loaded only there. */
export const playgrounds = ['playground/csharp', 'playground/operations'];

export const routes: Routes = [
  { path: '', pathMatch: 'full', component: Front, title: 'PowerSharp: slides, written in C#', resolve: { data: () => inject(Content).read<FrontData>('front.json') } },
  ...playgrounds.map(path => ({
    path,
    loadComponent: () => import('./playground').then(file => file.Playground),
    title: async () => (await inject(Content).read<PlayData>(`${path}.json`))?.title ?? 'Playground',
    resolve: { data: () => inject(Content).read<PlayData>(`${path}.json`) },
  })),
  { path: '**', component: Page, title: async route => (await inject(Content).read<PageData>(fileOf(route)))?.title ?? 'Page not found | PowerSharp', resolve: { found: page } },
];
