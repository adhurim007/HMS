import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { FeedbackHostComponent } from './shared/ui';

@Component({
    selector: 'app-root',
    imports: [RouterOutlet, FeedbackHostComponent],
    templateUrl: './app.component.html',
    styleUrl: './app.component.scss'
})
export class AppComponent {
  title = 'hrmsh-frontend';
}
