import { FIELD_ERRORS, notBlankValidator } from '../../shared/forms/field-errors';
import { tr } from '../../core/i18n/i18n.service';
import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  ReactiveFormsModule,
  FormBuilder,
  Validators,
} from '@angular/forms';
import { PharmacyService } from './pharmacy.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { ProductListDto } from './pharmacy.api';
import { apiErrorMessage } from '../../core/utils/api-error';

@Component({
    selector: 'app-pharmacy-products-page',
    imports: [CommonModule, FormsModule, ReactiveFormsModule, FIELD_ERRORS, TranslatePipe],
    templateUrl: './products.page.html',
    styleUrl: './products.page.scss'
})
export class PharmacyProductsPage implements OnInit {
  products: ProductListDto[] = [];
  total = 0;
  page = 1;
  pageSize = 10;
  loading = false;

  search = '';
  isActiveFilter: boolean | null = true;

  editingId: number | null = null;
  saveError = '';
  form = this.fb.group({
    code: ['', [Validators.required, notBlankValidator, Validators.maxLength(50)]],
    name: ['', [Validators.required, notBlankValidator, Validators.maxLength(200)]],
    genericName: [''],
    barcode: ['', [Validators.maxLength(64), Validators.pattern(/^\s*[0-9A-Za-z.\-]*\s*$/)]],
    strength: [''],
    unit: [''],
    defaultSalePrice: [0, Validators.min(0)],
    reorderLevel: [null as number | null, Validators.min(0)],
    isActive: [true],
  });

  constructor(
    private readonly pharmacy: PharmacyService,
    private readonly fb: FormBuilder,
  ) {}

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading = true;
    this.pharmacy
      .getProducts({
        page: this.page,
        pageSize: this.pageSize,
        search: this.search || null,
        isActive: this.isActiveFilter,
        sortBy: 'Name',
        sortDescending: false,
      })
      .subscribe({
        next: (res) => {
          this.loading = false;
          this.products = res.items;
          this.total = res.totalCount;
        },
        error: () => {
          this.loading = false;
        },
      });
  }

  onSearchChange(): void {
    this.page = 1;
    this.load();
  }

  applyFilters(): void {
    this.page = 1;
    this.load();
  }

  changePage(delta: number): void {
    const next = this.page + delta;
    if (next < 1) return;
    const max = Math.max(1, Math.ceil(this.total / this.pageSize));
    if (next > max) return;
    this.page = next;
    this.load();
  }

  changePageSize(size: number): void {
    this.pageSize = size;
    this.page = 1;
    this.load();
  }

  startCreate(): void {
    this.editingId = null;
    this.form.reset({
      code: '',
      name: '',
      genericName: '',
      barcode: '',
      strength: '',
      unit: '',
      defaultSalePrice: 0,
      reorderLevel: null,
      isActive: true,
    });
  }

  startEdit(p: ProductListDto): void {
    this.editingId = p.id;
    this.form.reset({
      code: p.code,
      name: p.name,
      genericName: p.genericName ?? '',
      barcode: p.barcode ?? '',
      strength: '',
      unit: p.unit ?? '',
      defaultSalePrice: p.defaultSalePrice ?? 0,
      reorderLevel: (p as any).reorderLevel ?? null,
      isActive: p.isActive,
    });
  }

  cancelEdit(): void {
    this.startCreate();
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.value;
    if (this.editingId == null) {
      this.pharmacy
        .createProduct({
          code: v.code!,
          name: v.name!,
          genericName: v.genericName || null,
          barcode: v.barcode?.trim() || null,
          strength: v.strength || null,
          unit: v.unit || null,
          defaultSalePrice:
            v.defaultSalePrice != null
              ? Number(v.defaultSalePrice)
              : null,
          reorderLevel:
            v.reorderLevel != null && String(v.reorderLevel) !== ''
              ? Number(v.reorderLevel)
              : null,
        })
        .subscribe({
          next: () => {
            this.saveError = '';
            this.startCreate();
            this.load();
          },
          error: (err) => (this.saveError = apiErrorMessage(err)),
        });
    } else {
      this.pharmacy
        .updateProduct(this.editingId, {
          name: v.name!,
          genericName: v.genericName || null,
          barcode: v.barcode?.trim() || null,
          strength: v.strength || null,
          unit: v.unit || null,
          defaultSalePrice:
            v.defaultSalePrice != null
              ? Number(v.defaultSalePrice)
              : null,
          reorderLevel:
            v.reorderLevel != null && String(v.reorderLevel) !== ''
              ? Number(v.reorderLevel)
              : null,
          isActive: !!v.isActive,
        })
        .subscribe({
          next: () => {
            this.saveError = '';
            this.startCreate();
            this.load();
          },
          error: (err) => (this.saveError = apiErrorMessage(err)),
        });
    }
  }

  delete(p: ProductListDto): void {
    if (!confirm(tr('ui.deleteProductName', { name: p.name }))) return;
    this.pharmacy.deleteProduct(p.id).subscribe({
      next: () => this.load(),
    });
  }
}

