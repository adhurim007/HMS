import { Pipe, PipeTransform } from '@angular/core';
import { I18nService, TranslationParams } from './i18n.service';

/** {{ 'key' | t }} or {{ 'key' | t: { name: value } }} */
@Pipe({
  name: 't',
  pure: false,
})
export class TranslatePipe implements PipeTransform {
  constructor(private readonly i18n: I18nService) {}

  transform(key: string, params?: TranslationParams | null): string {
    return this.i18n.t(key, params);
  }
}
