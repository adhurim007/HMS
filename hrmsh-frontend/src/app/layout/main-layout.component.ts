import { Component, HostListener, OnInit, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { forkJoin } from 'rxjs';
import { NgClass } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PermissionsService, MyPermissions, moduleOfPath } from '../core/services/permissions.service';
import { AuthService } from '../core/services/auth.service';
import { I18nService, SUPPORTED_LANGS } from '../core/i18n/i18n.service';
import { TranslatePipe } from '../core/i18n/translate.pipe';
import { MenusService } from '../features/admin/menus/menus.service';
import { MenuDto } from '../features/admin/menus/menus.api';
import { NotificationsService } from '../features/notifications/notifications.service';
import { NotificationDto } from '../features/notifications/notifications.api';
import { FacilitiesService } from '../features/admin/facilities/facilities.service';
import { FacilityDto } from '../features/admin/facilities/facilities.api';
import { FacilityContextService } from '../core/services/facility-context.service';
import { GlobalSearchComponent } from './global-search.component';
import { CriticalAlertBannerComponent } from '../features/diagnostics/critical-alert-banner.component';

interface NavItem {
  id: number;
  name: string;
  menuKey: string;
  url?: string | null;
  icon?: string | null;
  children: NavItem[];
  expanded?: boolean;
}

@Component({
    selector: 'app-main-layout',
    imports: [
        RouterOutlet,
        RouterLink,
        RouterLinkActive,
        NgClass,
        FormsModule,
        TranslatePipe,
        GlobalSearchComponent,
        CriticalAlertBannerComponent,
    ],
    templateUrl: './main-layout.component.html',
    styleUrl: './main-layout.component.scss'
})
export class MainLayoutComponent implements OnInit {
  year = new Date().getFullYear();
  userEmail: string | null = null;
  readonly languages = SUPPORTED_LANGS;

  navItems: NavItem[] = [];
  loadingMenus = false;

  notifications: NotificationDto[] = [];
  unreadCount = 0;
  notificationsLoading = false;
  notificationsOpen = false;
  facilities: FacilityDto[] = [];
  facilityInput = '';
  selectedFacilityId: number | null = null;

  /** Desktop: sidebar shrunk to an icon rail (remembered per browser). */
  collapsed = localStorage.getItem('hms.sidebarCollapsed') === '1';
  /** Phones/tablets: sidebar open as a drawer over the page. */
  drawerOpen = false;
  userMenuOpen = false;

  /** Up to four leaf menu items for the phone bottom bar; the rest stay in the drawer ("More"). */
  get bottomNavItems(): NavItem[] {
    const leaves: NavItem[] = [];
    const walk = (items: NavItem[]) => {
      for (const item of items) {
        if (item.children.length) walk(item.children);
        else if (item.url) leaves.push(item);
      }
    };
    walk(this.navItems);
    return leaves.slice(0, 4);
  }

  get userInitials(): string {
    const name = (this.userEmail ?? '').split('@')[0];
    const parts = name.split(/[._-]+/).filter(Boolean);
    const letters = parts.length > 1 ? parts[0][0] + parts[1][0] : name.slice(0, 2);
    return letters.toUpperCase() || '?';
  }

  get activeFacilityName(): string | null {
    return this.facilities.find((f) => f.id === this.selectedFacilityId)?.name ?? null;
  }

  toggleCollapsed(): void {
    this.collapsed = !this.collapsed;
    localStorage.setItem('hms.sidebarCollapsed', this.collapsed ? '1' : '0');
  }

  openDrawer(): void {
    this.drawerOpen = true;
  }

  closeDrawer(): void {
    this.drawerOpen = false;
  }

  @HostListener('document:click')
  closePopovers(): void {
    this.userMenuOpen = false;
    this.notificationsOpen = false;
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.closePopovers();
    this.closeDrawer();
  }

  onFacilitySelected(facilityId: number | null): void {
    this.selectedFacilityId = facilityId;
    const selected = this.facilities.find((f) => f.id === facilityId);
    this.facilityInput = selected ? this.getFacilityOptionLabel(selected) : '';
    this.facilityContext.setActiveFacilityId(facilityId);
  }

  private readonly router = inject(Router);
  private readonly permissions = inject(PermissionsService);

  constructor(
    private readonly auth: AuthService,
    public readonly i18n: I18nService,
    private readonly menusService: MenusService,
    private readonly notificationsService: NotificationsService,
    private readonly facilitiesService: FacilitiesService,
    private readonly facilityContext: FacilityContextService,
  ) {}

  ngOnInit(): void {
    document.documentElement.setAttribute('data-layout', 'vertical');
    this.applyTheme(this.theme);
    document.documentElement.setAttribute('data-layout-width', 'fluid');
    document.documentElement.setAttribute('data-sidebar-size', 'lg');
    this.userEmail = this.auth.getEmail();
    this.selectedFacilityId = this.facilityContext.getActiveFacilityId();
    if (this.isAuthenticated()) {
      this.loadFacilities();
      this.loadNavigationMenus();
      this.refreshUnreadCount();
    }
  }

  /** Light / dark theme, remembered per browser and defaulting to the OS preference. */
  theme: 'light' | 'dark' =
    (localStorage.getItem('theme') as 'light' | 'dark' | null) ??
    (window.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');

  toggleTheme(): void {
    this.applyTheme(this.theme === 'dark' ? 'light' : 'dark');
  }

  private applyTheme(theme: 'light' | 'dark'): void {
    this.theme = theme;
    localStorage.setItem('theme', theme);
    document.documentElement.setAttribute('data-bs-theme', theme);
    document.documentElement.setAttribute('data-layout-mode', theme);
    document.documentElement.setAttribute('data-topbar', theme === 'dark' ? 'dark' : 'light');
    document.documentElement.setAttribute('data-sidebar', theme === 'dark' ? 'dark' : 'light');
  }

  toggleNotificationsDropdown(): void {
    this.userMenuOpen = false;
    this.notificationsOpen = !this.notificationsOpen;
    if (this.notificationsOpen) {
      this.loadNotifications();
    }
  }

  loadNotifications(): void {
    this.notificationsLoading = true;
    this.notificationsService.getList().subscribe({
      next: (list) => {
        this.notificationsLoading = false;
        this.notifications = list;
        this.unreadCount = list.filter((n) => !n.isRead).length;
      },
      error: () => (this.notificationsLoading = false),
    });
  }

  refreshUnreadCount(): void {
    if (!this.isAuthenticated()) return;
    this.notificationsService.getUnreadCount().subscribe((c) => (this.unreadCount = c));
  }

  markNotificationRead(n: NotificationDto): void {
    if (n.isRead) return;
    this.notificationsService.markRead(n.type, n.key).subscribe({
      next: () => {
        n.isRead = true;
        this.unreadCount = Math.max(0, this.unreadCount - 1);
      },
    });
  }

  closeNotificationsDropdown(): void {
    this.notificationsOpen = false;
  }

  logout(): void {
    this.auth.logout();
  }

  isAuthenticated(): boolean {
    return this.auth.isAuthenticated();
  }

  onFacilityChanged(rawValue: string): void {
    const text = (rawValue ?? '').trim();
    if (!text) {
      this.facilityInput = '';
      this.selectedFacilityId = null;
      this.facilityContext.setActiveFacilityId(null);
      return;
    }

    const selected = this.facilities.find((f) => this.getFacilityOptionLabel(f).toLowerCase() === text.toLowerCase());
    const facilityId = selected?.id ?? null;
    this.facilityInput = selected ? this.getFacilityOptionLabel(selected) : text;
    this.selectedFacilityId = facilityId;
    this.facilityContext.setActiveFacilityId(facilityId);
  }

  getFacilityOptionLabel(facility: FacilityDto): string {
    return facility.code ? `${facility.name} (${facility.code})` : facility.name;
  }

  private loadNavigationMenus(): void {
    this.loadingMenus = true;
    // Use my-menus so any role (e.g. Doctor) can load their assigned menus without needing admin APIs.
    forkJoin([this.menusService.getMyMenus(), this.permissions.mine()]).subscribe({
      next: ([menus, permissions]) => {
        this.loadingMenus = false;
        this.buildNavTree(menus.filter((m) => m.isActive && (!m.url || this.canOpen(m.url, permissions))));
        // A heading left without pages.
        this.navItems = this.navItems.filter((n) => n.url || n.children.length > 0);
      },
      error: () => {
        this.loadingMenus = false;
        this.navItems = [];
      },
    });
  }

  /** The same rule as the route guards: the menu offers only pages that would open. */
  private canOpen(url: string, p: MyPermissions): boolean {
    if (this.auth.hasRole('SuperAdmin')) return true;
    const path = url.replace(/^\//, '').split(/[?#]/)[0];
    const module = moduleOfPath(path);
    if (module && p.grantedViews.includes(module)) return true;
    if (module && p.deniedViews.includes(module)) return false;
    const layout = this.router.config.find((r) => r.path === '' && r.children);
    const roles = layout?.children?.find((r) => r.path === path)?.data?.['roles'] as string[] | undefined;
    return !roles?.length || roles.some((r) => this.auth.hasRole(r));
  }

  private loadFacilities(): void {
    // Only administrators may list (and switch) facilities.
    if (!['SuperAdmin', 'HospitalAdmin', 'Manager'].some((r) => this.auth.hasRole(r))) return;
    this.facilitiesService
      .getFacilities({
        pageNumber: 1,
        pageSize: 200,
        sortBy: 'name',
        sortDesc: false,
      })
      .subscribe({
        next: (result) => {
          this.facilities = result.items ?? [];
          if (
            this.selectedFacilityId &&
            !this.facilities.some((f) => f.id === this.selectedFacilityId)
          ) {
            this.selectedFacilityId = null;
            this.facilityContext.setActiveFacilityId(null);
          }

          if (this.selectedFacilityId) {
            const selected = this.facilities.find((f) => f.id === this.selectedFacilityId);
            this.facilityInput = selected ? this.getFacilityOptionLabel(selected) : '';
          } else {
            this.facilityInput = '';
          }
        },
        error: () => {
          this.facilities = [];
        },
      });
  }

  private buildNavTree(menus: MenuDto[]): void {
    const byId = new Map<number, NavItem>();
    const roots: NavItem[] = [];

    const sorted = [...menus].sort(
      (a, b) =>
        a.displayOrder - b.displayOrder ||
        a.name.localeCompare(b.name, undefined, { sensitivity: 'base' }),
    );

    for (const m of sorted) {
      byId.set(m.id, {
        id: m.id,
        name: m.name,
        menuKey: m.menuKey,
        url: m.url,
        icon: m.icon,
        children: [],
        expanded: true,
      });
    }

    for (const node of byId.values()) {
      const parentId = menus.find((m) => m.id === node.id)?.parentId;
      if (parentId && byId.has(parentId)) {
        byId.get(parentId)!.children.push(node);
      } else {
        roots.push(node);
      }
    }

    this.navItems = roots;
  }
}
