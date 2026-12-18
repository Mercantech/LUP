export type EvaluationStatus = 'DRAFT' | 'OPEN' | 'CLOSED';
export type QuestionType =
  | 'SCALE'
  | 'TEXT'
  | 'SINGLE_CHOICE'
  | 'MULTI_CHOICE'
  | 'YES_NO';

export type Question = {
  id: string;
  type: QuestionType;
  text: string;
  scaleMin: number | null;
  scaleMax: number | null;
  scaleLabels?: string[];
  matrixItems?: string[];
  choiceOptions?: string[];
  order: number;
  required: boolean;
  sectionId?: string;
  stableKey?: string;
  showWhen?: import('./visibility').ShowWhen | null;
};

export type Section = {
  id: string;
  title: string;
  order: number;
  stableKey?: string;
  showWhen?: import('./visibility').ShowWhen | null;
  questions: Question[];
};

export type Evaluation = {
  id: string;
  title: string;
  classLabel: string;
  code: string;
  status: EvaluationStatus;
  createdAt: string;
  updatedAt: string;
  sections?: Section[];
  questions?: Question[];
  _count?: { questions: number; responses: number };
};

export type QuestionInput = {
  type: QuestionType;
  text: string;
  scaleMin?: number;
  scaleMax?: number;
  scaleLabels?: string[];
  matrixItems?: string[];
  choiceOptions?: string[];
  order?: number;
  required?: boolean;
  stableKey?: string;
  showWhen?: import('./visibility').ShowWhen | null;
};

export type SectionInput = {
  title: string;
  order?: number;
  stableKey?: string;
  showWhen?: import('./visibility').ShowWhen | null;
  questions: QuestionInput[];
};

export type SummaryResult = {
  evaluationId: string;
  title: string;
  classLabel: string;
  status: EvaluationStatus;
  totalResponses: number;
  questions: Array<{
    questionId: string;
    type: QuestionType;
    text: string;
    scaleMin?: number;
    scaleMax?: number;
    scaleLabels?: string[];
    matrixItems?: string[];
    choiceOptions?: string[];
    answerCount: number;
    selectionCount?: number;
    average?: number | null;
    distribution?: Record<string, number>;
    options?: Array<{ index: number; label: string; count: number }>;
    rows?: Array<{
      index: number;
      text: string;
      answerCount: number;
      average: number | null;
      distribution: Record<string, number>;
    }>;
    texts?: string[];
  }>;
};

export type ResponseRow = {
  id: string;
  submittedAt: string;
  answers: Array<{
    id: string;
    scaleValue: number | null;
    textValue: string | null;
    matrixItemIndex: number | null;
    choiceIndexes?: number[];
    question: {
      id: string;
      text: string;
      type: QuestionType;
      order: number;
      scaleMin: number | null;
      scaleMax: number | null;
      scaleLabels?: string[];
      matrixItems?: string[];
      choiceOptions?: string[];
    };
  }>;
};

export type AiInsightResult = {
  type: 'texts' | 'report';
  title: string;
  classLabel: string;
  totalResponses: number;
  content: string;
  generatedAt: string;
};

export type AiBuilderChatResult = {
  reply: string;
  proposal: { sections: SectionInput[] } | null;
  generatedAt: string;
};

export type Template = {
  id: string;
  name: string;
  description: string | null;
  structure: SectionInput[];
  createdBy: string | null;
  createdAt: string;
  updatedAt: string;
};

export interface Bridge {
  invokeMethodAsync(method: 'Request', verb: string, path: string, body: string | null): Promise<{status: number; body: string}>;
  invokeMethodAsync(method: 'Navigate', path: string): Promise<void>;
}

type TemplateInput = { name: string; description?: string; sections: SectionInput[] };

export class EvaluationRequestError extends Error {
  readonly status: number;
  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}

export function createApi(bridge: Bridge) {
  async function request<T>(path: string, verb = 'GET', payload?: unknown): Promise<T> {
    const {status, body} = await bridge.invokeMethodAsync('Request', verb, path,
      payload === undefined ? null : JSON.stringify(payload));
    let data;
    try {
      data = body ? JSON.parse(body) : undefined;
    } catch {
      throw new EvaluationRequestError(status, 'LUP kunne ikke læse svaret. Prøv igen.');
    }
    if (status < 200 || status >= 300) {
      const message = data?.message || data?.detail || data?.error || data?.title;
      throw new EvaluationRequestError(status, Array.isArray(message) ? message.join(', ') : message || 'LUP kunne ikke gennemføre handlingen.');
    }
    return data as T;
  }

  return {
    listEvaluations: () => request<Evaluation[]>('/evaluations'),
    createEvaluation: (data: {title: string; classLabel: string; templateId?: string; code?: string}) =>
      request<Evaluation>('/evaluations', 'POST', data),
    listTemplates: () => request<Template[]>('/templates'),
    getTemplate: (id: string) => request<Template>(`/templates/${id}`),
    createTemplate: (data: TemplateInput) => request<Template>('/templates', 'POST', data),
    updateTemplate: (id: string, data: TemplateInput) => request<Template>(`/templates/${id}`, 'PUT', data),
    deleteTemplate: (id: string) => request<void>(`/templates/${id}`, 'DELETE'),
    createTemplateFromEvaluation: (id: string, data: {name: string; description?: string}) =>
      request<Template>(`/templates/from-evaluation/${id}`, 'POST', data),
    getEvaluation: (id: string) => request<Evaluation>(`/evaluations/${id}`),
    updateEvaluation: (id: string, data: {title: string; classLabel: string}) =>
      request<Evaluation>(`/evaluations/${id}`, 'PATCH', data),
    updateStatus: (id: string, status: EvaluationStatus) =>
      request<Evaluation>(`/evaluations/${id}/status`, 'PATCH', {status}),
    upsertStructure: (id: string, sections: SectionInput[]) =>
      request<Evaluation>(`/evaluations/${id}/structure`, 'PUT', {sections}),
    deleteEvaluation: (id: string) => request<void>(`/evaluations/${id}`, 'DELETE'),
    summary: (id: string) => request<SummaryResult>(`/evaluations/${id}/results/summary`),
    responses: (id: string) => request<ResponseRow[]>(`/evaluations/${id}/results/responses`),
    aiTextsRecap: (id: string) => request<AiInsightResult>(`/evaluations/${id}/ai/texts`, 'POST', {}),
    aiFullReport: (id: string) => request<AiInsightResult>(`/evaluations/${id}/ai/report`, 'POST', {}),
    aiBuilderChat: (id: string, data: {
      messages: Array<{role: 'user' | 'assistant'; content: string}>;
      currentStructure?: SectionInput[];
    }) => request<AiBuilderChatResult>(`/evaluations/${id}/ai/builder-chat`, 'POST', data),
  };
}
