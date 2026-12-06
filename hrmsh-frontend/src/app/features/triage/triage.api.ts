import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';

export type TriageLevel = 'Immediate' | 'VeryUrgent' | 'Urgent' | 'Standard' | 'NonUrgent';

export type TriageSign =
  | 'AirwayCompromise' | 'NotBreathing' | 'Shock' | 'ActiveSeizure' | 'MajorHaemorrhage'
  | 'ChestPain' | 'StrokeSigns' | 'SevereBreathingDifficulty' | 'AlteredConsciousness' | 'PoisoningOrOverdose'
  | 'SevereAllergicReaction' | 'PregnancyWithBleeding'
  | 'ModerateBreathingDifficulty' | 'PersistentVomiting' | 'DehydrationSigns' | 'HeadInjury'
  | 'MinorInjury' | 'MinorIllness'
  | 'AdministrativeOrRepeatPrescription';

/** Most urgent first. */
export const TRIAGE_LEVELS: TriageLevel[] = ['Immediate', 'VeryUrgent', 'Urgent', 'Standard', 'NonUrgent'];

export const TRIAGE_META: Record<TriageLevel, { color: string; text: string; minutes: number }> = {
  Immediate: { color: '#dc3545', text: '#fff', minutes: 0 },
  VeryUrgent: { color: '#fd7e14', text: '#fff', minutes: 10 },
  Urgent: { color: '#ffc107', text: '#212529', minutes: 60 },
  Standard: { color: '#198754', text: '#fff', minutes: 120 },
  NonUrgent: { color: '#0d6efd', text: '#fff', minutes: 240 },
};

/** Danger signs grouped by the level they set. */
export const TRIAGE_SIGNS: { level: TriageLevel; signs: TriageSign[] }[] = [
  { level: 'Immediate', signs: ['AirwayCompromise', 'NotBreathing', 'Shock', 'ActiveSeizure', 'MajorHaemorrhage'] },
  {
    level: 'VeryUrgent',
    signs: ['ChestPain', 'StrokeSigns', 'SevereBreathingDifficulty', 'AlteredConsciousness', 'PoisoningOrOverdose', 'SevereAllergicReaction', 'PregnancyWithBleeding'],
  },
  { level: 'Urgent', signs: ['ModerateBreathingDifficulty', 'PersistentVomiting', 'DehydrationSigns', 'HeadInjury'] },
  { level: 'Standard', signs: ['MinorInjury', 'MinorIllness'] },
  { level: 'NonUrgent', signs: ['AdministrativeOrRepeatPrescription'] },
];

export function triageRank(level: TriageLevel): number {
  return TRIAGE_LEVELS.indexOf(level);
}

export interface TriageInput {
  respiratoryRate?: number | null;
  spO2?: number | null;
  onSupplementalOxygen: boolean;
  temperature?: number | null;
  systolicBp?: number | null;
  diastolicBp?: number | null;
  heartRate?: number | null;
  /** 0 Alert, 1 New confusion, 2 Voice, 3 Pain, 4 Unresponsive */
  consciousness: number;
  painScore?: number | null;
  bloodGlucose?: number | null;
  signs: TriageSign[];
}

export interface TriageFinding {
  level: TriageLevel;
  reason: string;
}

export interface TriageSuggestion {
  level: TriageLevel;
  targetMinutes: number;
  news2Score?: number | null;
  findings: TriageFinding[];
}

export interface TriageAssessment {
  id: number;
  patientId: number;
  queueTicketId?: number | null;
  vitalSignsId?: number | null;
  assessedAt: string;
  assessedByName?: string | null;
  chiefComplaint: string;
  signs: TriageSign[];
  suggestedLevel: TriageLevel;
  level: TriageLevel;
  targetMinutes: number;
  overrideReason?: string | null;
  notes?: string | null;
}

export interface SaveTriage {
  chiefComplaint: string;
  input: TriageInput;
  level: TriageLevel | null;
  overrideReason?: string | null;
  notes?: string | null;
}

@Injectable({ providedIn: 'root' })
export class TriageService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/triage`;

  suggest(patientId: number | null, input: TriageInput): Observable<TriageSuggestion> {
    return this.http.post<{ data: TriageSuggestion }>(`${this.base}/suggest`, { patientId, input }).pipe(map((r) => r.data));
  }

  save(ticketId: number, body: SaveTriage): Observable<TriageAssessment> {
    return this.http.post<{ data: TriageAssessment }>(`${this.base}/tickets/${ticketId}`, body).pipe(map((r) => r.data));
  }

  history(patientId: number): Observable<TriageAssessment[]> {
    return this.http.get<{ data: TriageAssessment[] }>(`${this.base}/patients/${patientId}`).pipe(map((r) => r.data ?? []));
  }
}
