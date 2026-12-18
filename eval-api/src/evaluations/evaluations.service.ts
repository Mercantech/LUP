import {
  BadRequestException,
  Injectable,
  NotFoundException,
  ServiceUnavailableException,
} from '@nestjs/common';
import { EvaluationStatus, Prisma, QuestionType } from '@prisma/client';
import { randomInt } from 'node:crypto';
import { PrismaService } from '../prisma/prisma.service';
import { CreateEvaluationDto } from './dto/create-evaluation.dto';
import { UpdateEvaluationDto } from './dto/update-evaluation.dto';
import {
  QuestionInputDto,
  UpsertStructureDto,
} from './dto/upsert-questions.dto';
import { UpdateStatusDto } from './dto/update-status.dto';
import { AiBuilderChatDto } from './dto/ai-builder-chat.dto';
import { mapQuestionData, StructureSection, validScaleRange } from '../common/structure.util';
import {
  conditionsFromShowWhen,
  normalizeShowWhen,
} from '../common/visibility';
import { TemplatesService } from '../templates/templates.service';
import { AiService } from '../ai/ai.service';

const QUESTION_TYPES = new Set<string>(Object.values(QuestionType));

type BuilderProposalSection = {
  title: string;
  order?: number;
  stableKey?: string;
  showWhen?: Record<string, unknown> | null;
  questions: QuestionInputDto[];
};

const CODE_ALPHABET = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';

const evaluationDetailInclude = {
  sections: {
    orderBy: { order: 'asc' as const },
    include: {
      questions: { orderBy: { order: 'asc' as const } },
    },
  },
  questions: { orderBy: { order: 'asc' as const } },
  _count: { select: { responses: true, questions: true } },
};

@Injectable()
export class EvaluationsService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly templatesService: TemplatesService,
    private readonly aiService: AiService,
  ) {}

  async list(teacherId: string) {
    return this.prisma.evaluation.findMany({
      where: { createdBy: teacherId },
      orderBy: { updatedAt: 'desc' },
      include: {
        _count: { select: { questions: true, responses: true } },
      },
    });
  }

  async create(teacherId: string, dto: CreateEvaluationDto) {
    const code = dto.code?.trim()
      ? await this.resolveCustomCode(dto.code)
      : await this.generateUniqueCode();

    let templateSections: StructureSection[] | null = null;
    if (dto.templateId) {
      const template = await this.templatesService.getOne(dto.templateId);
      templateSections = this.templatesService.getStructure(template);
    }

    return this.prisma.$transaction(async (tx) => {
      const evaluation = await tx.evaluation.create({
        data: {
          title: dto.title,
          classLabel: dto.classLabel,
          code,
          createdBy: teacherId,
          status: EvaluationStatus.DRAFT,
        },
      });

      if (templateSections && templateSections.length > 0) {
        for (const [sIndex, section] of templateSections.entries()) {
          await tx.section.create({
            data: {
              evaluationId: evaluation.id,
              title: section.title.trim(),
              order: section.order ?? sIndex,
              stableKey:
                section.stableKey?.trim() ||
                `sec-${sIndex}-${Date.now().toString(36)}`,
              showWhen:
                (normalizeShowWhen(section.showWhen ?? null) as
                  | Prisma.InputJsonValue
                  | undefined) ?? undefined,
              questions: {
                create: (section.questions || []).map((q, qIndex) =>
                  mapQuestionData(evaluation.id, q, qIndex, sIndex),
                ),
              },
            },
          });
        }
      } else {
        await tx.section.create({
          data: {
            evaluationId: evaluation.id,
            title: 'Sektion 1',
            order: 0,
            stableKey: `sec-0-${Date.now().toString(36)}`,
          },
        });
      }

      return tx.evaluation.findUnique({
        where: { id: evaluation.id },
        include: evaluationDetailInclude,
      });
    });
  }

  async getOne(teacherId: string, id: string) {
    const evaluation = await this.prisma.evaluation.findUnique({
      where: { id, createdBy: teacherId },
      include: evaluationDetailInclude,
    });
    if (!evaluation) {
      throw new NotFoundException('Evaluering ikke fundet');
    }
    return evaluation;
  }

  private async lockOwned(tx: Prisma.TransactionClient, teacherId: string, id: string) {
    // Pairs with FOR SHARE on anonymous submission. Check response counts
    // only after acquiring this lock, including on simultaneous first answers.
    const [evaluation] = await tx.$queryRaw<{ status: EvaluationStatus }[]>`
      SELECT "status"::text FROM "Evaluation"
      WHERE "id" = ${id} AND "createdBy" = ${teacherId} FOR UPDATE
    `;
    if (!evaluation) throw new NotFoundException('Evaluering ikke fundet');
    return evaluation;
  }

  async update(teacherId: string, id: string, dto: UpdateEvaluationDto) {
    await this.getOne(teacherId, id);
    return this.prisma.evaluation.update({
      where: { id, createdBy: teacherId },
      data: {
        title: dto.title,
        classLabel: dto.classLabel,
      },
      include: evaluationDetailInclude,
    });
  }

  async updateStatus(teacherId: string, id: string, dto: UpdateStatusDto) {
    return this.prisma.$transaction(async tx => {
      await this.lockOwned(tx, teacherId, id);
      if (dto.status === EvaluationStatus.OPEN &&
          !await tx.question.count({ where: { evaluationId: id } })) {
        throw new BadRequestException(
          'Tilføj mindst ét spørgsmål før evalueringen åbnes',
        );
      }
      return tx.evaluation.update({
        where: { id, createdBy: teacherId },
        data: { status: dto.status },
        include: evaluationDetailInclude,
      });
    });
  }

  async upsertStructure(teacherId: string, id: string, dto: UpsertStructureDto) {
    if (dto.sections.some((s) => !s.title.trim())) {
      throw new BadRequestException('Alle sektioner skal have et navn');
    }

    const allQuestions = dto.sections.flatMap((s) => s.questions);
    for (const q of allQuestions) {
      this.validateQuestionInput(q);
    }
    if (allQuestions.length === 0) {
      throw new BadRequestException('Tilføj mindst ét spørgsmål');
    }

    this.validateBranching(dto);

    return this.prisma.$transaction(async (tx) => {
      const evaluation = await this.lockOwned(tx, teacherId, id);
      if (evaluation.status === EvaluationStatus.CLOSED) {
        throw new BadRequestException(
          'Kan ikke ændre spørgsmål på en lukket evaluering',
        );
      }
      if (await tx.response.findFirst({ where: { evaluationId: id }, select: { id: true } })) {
        throw new BadRequestException(
          'Der er allerede svar. Gem evalueringen som skabelon og opret en ny for at ændre spørgsmålene.',
        );
      }
      await tx.section.deleteMany({ where: { evaluationId: id } });

      for (const [sIndex, section] of dto.sections.entries()) {
        const sectionKey =
          section.stableKey?.trim() ||
          `sec-${sIndex}-${Date.now().toString(36)}`;
        const sectionShowWhen = normalizeShowWhen(section.showWhen ?? null);
        await tx.section.create({
          data: {
            evaluationId: id,
            title: section.title.trim(),
            order: section.order ?? sIndex,
            stableKey: sectionKey,
            showWhen:
              (sectionShowWhen as Prisma.InputJsonValue | null) ?? undefined,
            questions: {
              create: section.questions.map((q, qIndex) =>
                mapQuestionData(id, q, qIndex, sIndex),
              ),
            },
          },
        });
      }

      return tx.evaluation.update({
        where: { id, createdBy: teacherId },
        data: { updatedAt: new Date() },
        include: evaluationDetailInclude,
      });
    });
  }

  private validateBranching(dto: UpsertStructureDto) {
    const questionOrder = new Map<string, number>();
    const sectionOrder = new Map<string, number>();
    const allKeys = new Set<string>();
    let seq = 0;

    for (const [sIndex, section] of dto.sections.entries()) {
      const sKey =
        section.stableKey?.trim() || `sec-${sIndex}`;
      if (allKeys.has(sKey)) {
        throw new BadRequestException(`Duplikeret stableKey: ${sKey}`);
      }
      allKeys.add(sKey);
      sectionOrder.set(sKey, seq++);
      for (const [qIndex, q] of section.questions.entries()) {
        const qKey = q.stableKey?.trim() || `q-${sIndex}-${qIndex}`;
        if (allKeys.has(qKey)) {
          throw new BadRequestException(`Duplikeret stableKey: ${qKey}`);
        }
        allKeys.add(qKey);
        questionOrder.set(qKey, seq++);
      }
    }

    const checkShowWhen = (
      targetKey: string,
      targetSeq: number,
      showWhenRaw: unknown,
      label: string,
    ) => {
      const showWhen = normalizeShowWhen(showWhenRaw);
      for (const cond of conditionsFromShowWhen(showWhen)) {
        if (!questionOrder.has(cond.sourceKey)) {
          throw new BadRequestException(
            `${label} (${targetKey}): ukendt kilde ${cond.sourceKey}`,
          );
        }
        const sourceSeq = questionOrder.get(cond.sourceKey)!;
        if (sourceSeq >= targetSeq) {
          throw new BadRequestException(
            `${label} (${targetKey}): kilden skal komme før målet i rækkefølgen`,
          );
        }
      }
    };

    seq = 0;
    for (const [sIndex, section] of dto.sections.entries()) {
      const sKey = section.stableKey?.trim() || `sec-${sIndex}`;
      const sSeq = sectionOrder.get(sKey)!;
      checkShowWhen(sKey, sSeq, section.showWhen, 'Sektion');
      for (const [qIndex, q] of section.questions.entries()) {
        const qKey = q.stableKey?.trim() || `q-${sIndex}-${qIndex}`;
        const qSeq = questionOrder.get(qKey)!;
        checkShowWhen(qKey, qSeq, q.showWhen, 'Spørgsmål');
      }
    }
  }

  private validateQuestionInput(q: QuestionInputDto) {
    if (!q.text?.trim()) {
      throw new BadRequestException('Alle spørgsmål skal have tekst');
    }
    if (q.type === QuestionType.SCALE) {
      const min = q.scaleMin ?? 1;
      const max = q.scaleMax ?? 5;
      if (!validScaleRange(min, max)) {
        throw new BadRequestException(
          'Skalaens maksimum skal være mellem 1 og 100 højere end minimum',
        );
      }
      const steps = max - min + 1;
      const trimmedLabels = (q.scaleLabels ?? []).map((label) => label.trim());
      const hasLabels = trimmedLabels.some(Boolean);
      if (hasLabels) {
        if (trimmedLabels.length !== steps) {
          throw new BadRequestException(
            `Antal skalalabels skal matche antal trin (${steps})`,
          );
        }
        if (trimmedLabels.some((label) => !label)) {
          throw new BadRequestException(
            'Udfyld label for alle trin, eller lad dem alle være tomme',
          );
        }
      }
      const matrixItems = (q.matrixItems ?? [])
        .map((item) => item.trim())
        .filter(Boolean);
      if (matrixItems.length === 0) {
        throw new BadRequestException(
          'Skalaspørgsmål skal have mindst én række/udsagn',
        );
      }
    }

    if (
      q.type === QuestionType.SINGLE_CHOICE ||
      q.type === QuestionType.MULTI_CHOICE
    ) {
      const options = (q.choiceOptions ?? [])
        .map((o) => o.trim())
        .filter(Boolean);
      if (options.length < 2) {
        throw new BadRequestException(
          'Valgspørgsmål skal have mindst to svarmuligheder',
        );
      }
    }
  }

  async remove(teacherId: string, id: string) {
    const result = await this.prisma.evaluation.deleteMany({ where: { id, createdBy: teacherId } });
    if (!result.count) throw new NotFoundException('Evaluering ikke fundet');
    return { ok: true };
  }

  async summary(teacherId: string, id: string) {
    const evaluation = await this.getOne(teacherId, id);
    const responses = await this.prisma.response.findMany({
      where: { evaluationId: id },
      include: { answers: true },
    });

    const totalResponses = responses.length;
    const questions = evaluation.questions.map((question) => {
      const answers = responses.flatMap((r) =>
        r.answers.filter((a) => a.questionId === question.id),
      );

      if (question.type === QuestionType.SCALE) {
        const min = question.scaleMin ?? 1;
        const max = question.scaleMax ?? 5;
        const matrixItems = question.matrixItems ?? [];
        const rows =
          matrixItems.length > 0
            ? matrixItems.map((itemText, rowIndex) => {
                const rowAnswers = answers.filter(
                  (a) => a.matrixItemIndex === rowIndex,
                );
                const values = rowAnswers
                  .map((a) => a.scaleValue)
                  .filter((v): v is number => v !== null && v !== undefined);
                const distribution: Record<string, number> = {};
                for (let i = min; i <= max; i++) {
                  distribution[String(i)] = 0;
                }
                for (const v of values) {
                  distribution[String(v)] = (distribution[String(v)] ?? 0) + 1;
                }
                const average =
                  values.length > 0
                    ? values.reduce((sum, v) => sum + v, 0) / values.length
                    : null;
                return {
                  index: rowIndex,
                  text: itemText,
                  answerCount: values.length,
                  average,
                  distribution,
                };
              })
            : [
                (() => {
                  const values = answers
                    .map((a) => a.scaleValue)
                    .filter((v): v is number => v !== null && v !== undefined);
                  const distribution: Record<string, number> = {};
                  for (let i = min; i <= max; i++) {
                    distribution[String(i)] = 0;
                  }
                  for (const v of values) {
                    distribution[String(v)] =
                      (distribution[String(v)] ?? 0) + 1;
                  }
                  const average =
                    values.length > 0
                      ? values.reduce((sum, v) => sum + v, 0) / values.length
                      : null;
                  return {
                    index: 0,
                    text: question.text,
                    answerCount: values.length,
                    average,
                    distribution,
                  };
                })(),
              ];

        const flatValues = answers
          .map((a) => a.scaleValue)
          .filter((v): v is number => v !== null && v !== undefined);
        const average =
          flatValues.length > 0
            ? flatValues.reduce((sum, v) => sum + v, 0) / flatValues.length
            : null;

        return {
          questionId: question.id,
          type: question.type,
          text: question.text,
          scaleMin: min,
          scaleMax: max,
          scaleLabels: question.scaleLabels ?? [],
          matrixItems,
          answerCount: flatValues.length,
          average,
          rows,
          distribution: rows.length === 1 ? rows[0].distribution : undefined,
        };
      }

      if (question.type === QuestionType.TEXT) {
        const texts = answers
          .map((a) => a.textValue)
          .filter((v): v is string => !!v && v.trim().length > 0);
        return {
          questionId: question.id,
          type: question.type,
          text: question.text,
          answerCount: texts.length,
          texts,
        };
      }

      // SINGLE_CHOICE | MULTI_CHOICE | YES_NO
      const options =
        question.type === QuestionType.YES_NO
          ? ['Ja', 'Nej']
          : question.choiceOptions ?? [];
      const distribution: Record<string, number> = {};
      options.forEach((_, i) => {
        distribution[String(i)] = 0;
      });
      let selections = 0;
      for (const answer of answers) {
        for (const idx of answer.choiceIndexes ?? []) {
          distribution[String(idx)] = (distribution[String(idx)] ?? 0) + 1;
          selections += 1;
        }
      }
      return {
        questionId: question.id,
        type: question.type,
        text: question.text,
        choiceOptions: options,
        answerCount: answers.length,
        selectionCount: selections,
        distribution,
        options: options.map((label, index) => ({
          index,
          label,
          count: distribution[String(index)] ?? 0,
        })),
      };
    });

    return {
      evaluationId: id,
      title: evaluation.title,
      classLabel: evaluation.classLabel,
      status: evaluation.status,
      totalResponses,
      questions,
    };
  }

  async listResponses(teacherId: string, id: string) {
    await this.getOne(teacherId, id);
    return this.prisma.response.findMany({
      where: { evaluationId: id },
      orderBy: { submittedAt: 'desc' },
      include: {
        answers: {
          include: {
            question: {
              select: {
                id: true,
                text: true,
                type: true,
                order: true,
                scaleMin: true,
                scaleMax: true,
                scaleLabels: true,
                matrixItems: true,
                choiceOptions: true,
              },
            },
          },
        },
      },
    });
  }

  async aiTextsRecap(teacherId: string, id: string) {
    const summary = await this.summary(teacherId, id);
    const textBlocks = summary.questions
      .filter(
        (q: { type: QuestionType; texts?: string[] }) =>
          q.type === QuestionType.TEXT && (q.texts?.length ?? 0) > 0,
      )
      .map((q: { text: string; texts?: string[] }) => {
        const lines = (q.texts || [])
          .slice(0, 80)
          .map((t, i) => `${i + 1}. ${t}`)
          .join('\n');
        return `### ${q.text}\n${lines}`;
      });

    if (textBlocks.length === 0) {
      throw new BadRequestException('Ingen skriftlige svar at analysere');
    }

    const system = `Du er en dansk undervisningskonsulent. Du opsummerer anonyme elevsvar.
Skriv på dansk, klart og handlingsorienteret.
Brug Markdown med ## til sektionsoverskrifter og - til punktlister.
Hold punkterne korte (én linje). Opfind ikke citater – parafrasér tendenser.
Undgå personhenvisninger.`;

    const user = `Evaluering: ${summary.title} (${summary.classLabel})
Antal besvarelser: ${summary.totalResponses}

Skriftlige svar:
${textBlocks.join('\n\n')}

Lav en AI-recap i præcis denne struktur:

## Overordnede tendenser
- ...

## Det eleverne roser
- ...

## Det der bør ændres
- ...

## 3 konkrete anbefalinger til underviseren
1. **Titel:** kort anbefaling
2. **Titel:** kort anbefaling
3. **Titel:** kort anbefaling`;

    const content = await this.aiService.complete(system, user);
    return {
      type: 'texts' as const,
      title: summary.title,
      classLabel: summary.classLabel,
      totalResponses: summary.totalResponses,
      content,
      generatedAt: new Date().toISOString(),
    };
  }

  async aiFullReport(teacherId: string, id: string) {
    const summary = await this.summary(teacherId, id);
    if (summary.totalResponses === 0) {
      throw new BadRequestException('Ingen svar at lave rapport på endnu');
    }

    const formatAverage = new Intl.NumberFormat('da-DK', {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    });
    const scaleLines: string[] = [];
    for (const q of summary.questions) {
      if (q.type !== QuestionType.SCALE) continue;
      const rows =
        q.rows && q.rows.length > 0
          ? q.rows
          : [
              {
                text: q.text,
                average: q.average,
                answerCount: q.answerCount,
                distribution: q.distribution || {},
              },
            ];
      for (const row of rows) {
        const avg =
          row.average != null && q.scaleMax != null && q.scaleMax > 0
            ? `${formatAverage.format((row.average * 10) / q.scaleMax)}/10`
            : '–';
        const dist = Object.entries(row.distribution || {})
          .map(([k, v]) => `${k}:${v}`)
          .join(', ');
        scaleLines.push(
          `- [${q.text}] ${row.text} | gns ${avg} | n=${row.answerCount} | fordeling (${q.scaleMin}–${q.scaleMax}) ${dist}`,
        );
      }
    }

    const textBlocks = summary.questions
      .filter(
        (q: { type: QuestionType; texts?: string[] }) =>
          q.type === QuestionType.TEXT && (q.texts?.length ?? 0) > 0,
      )
      .map((q: { text: string; texts?: string[] }) => {
        const lines = (q.texts || [])
          .slice(0, 60)
          .map((t, i) => `${i + 1}. ${t}`)
          .join('\n');
        return `### ${q.text}\n${lines}`;
      });

    const choiceBlocks = summary.questions
      .filter(
        (q: { type: QuestionType }) =>
          q.type === QuestionType.SINGLE_CHOICE ||
          q.type === QuestionType.MULTI_CHOICE ||
          q.type === QuestionType.YES_NO,
      )
      .map(
        (q: {
          text: string;
          options?: Array<{ label: string; count: number }>;
        }) => {
          const opts = (q.options || [])
            .map((o) => `${o.label}: ${o.count}`)
            .join(', ');
          return `- ${q.text} → ${opts || 'ingen data'}`;
        },
      );

    const system = `Du er en dansk evalueringsanalytiker for undervisere.
Du laver en kort, professionel midtvejs-/evalueringsrapport på dansk.
Gengiv gennemsnit præcis som angivet med to decimaler og /10. Fordelinger viser antal på den oprindelige skala. Spring gennemsnit uden svar over.
Brug Markdown med ## til sektionsoverskrifter, - til punkter og nummererede lister til anbefalinger.
Basér dig kun på de data, du får. Undgå jargon. Vær ærlig men konstruktiv.`;

    const user = `Rapportgrundlag
Titel: ${summary.title}
Hold: ${summary.classLabel}
Status: ${summary.status}
Antal svar: ${summary.totalResponses}

SKALA-RESULTATER (gennemsnit ud af 10):
${scaleLines.join('\n') || '(ingen)'}

VALGSPØRGSMÅL:
${choiceBlocks.join('\n') || '(ingen)'}

SKRIFTLIGE SVAR:
${textBlocks.join('\n\n') || '(ingen)'}

Skriv en samlet rapport i præcis denne struktur:

## Executive summary
Kort afsnit på 5–8 linjer.

## Stærke sider
- ...

## Opmærksomhedspunkter
- ...

## Tendenser i de skriftlige svar
- ...

## Anbefalede næste skridt
1. ...
2. ...
3. ...
4. ...
5. ...

## Til holdet
Kort neutral afslutning underviseren kan dele.`;

    const content = await this.aiService.complete(system, user);
    return {
      type: 'report' as const,
      title: summary.title,
      classLabel: summary.classLabel,
      totalResponses: summary.totalResponses,
      content,
      generatedAt: new Date().toISOString(),
    };
  }

  async aiBuilderChat(teacherId: string, id: string, dto: AiBuilderChatDto) {
    const evaluation = await this.getOne(teacherId, id);

    const currentStructure =
      dto.currentStructure && dto.currentStructure.length > 0
        ? dto.currentStructure
        : evaluation.sections.map((section, sIndex) => ({
            title: section.title,
            order: section.order ?? sIndex,
            stableKey: section.stableKey,
            showWhen: (normalizeShowWhen(section.showWhen) as Record<
              string,
              unknown
            > | null) ?? null,
            questions: section.questions.map((q) => ({
              type: q.type,
              text: q.text,
              scaleMin: q.scaleMin ?? undefined,
              scaleMax: q.scaleMax ?? undefined,
              scaleLabels: q.scaleLabels ?? [],
              matrixItems: q.matrixItems ?? [],
              choiceOptions: q.choiceOptions ?? [],
              order: q.order,
              required: q.required,
              stableKey: q.stableKey,
              showWhen: (normalizeShowWhen(q.showWhen) as Record<
                string,
                unknown
              > | null) ?? null,
            })),
          }));

    const system = `Du er en dansk assistent der hjælper undervisere med at bygge elev-evalueringer i Eval Platform.
Svar altid på dansk. Vær konkret og kort.

Du skal ALTID svare med et JSON-objekt (ingen markdown udenom):
{
  "reply": "din besked til underviseren",
  "proposal": null eller { "sections": [ ... ] }
}

Sæt "proposal" til et komplet strukturforslag når underviseren beder om at oprette/ændre spørgsmål, sektioner eller forgrening — eller når du selv foreslår en konkret struktur. Ellers null.
Når proposal sættes, skal det være den FULDE struktur (alle sektioner), ikke kun ændrede dele. Bevar eksisterende stableKey hvor muligt.

Spørgsmålstyper: SCALE, TEXT, SINGLE_CHOICE, MULTI_CHOICE, YES_NO.

Schema for hvert spørgsmål:
- type, text, required (bool), stableKey (string), order (number)
- SCALE: scaleMin, scaleMax, scaleLabels (array), matrixItems (rækker, mindst én)
- SINGLE_CHOICE / MULTI_CHOICE: choiceOptions (mindst 2)
- YES_NO: choiceOptions ["Ja","Nej"] (valgfrit)
- showWhen: null eller { "sourceKey": "<stableKey>", "op": "...", ... } eller { "anyOf": [ ... ] }
  Ops: choiceEquals, choiceIn, choiceIncludesAny, choiceIncludesAll, scaleEq, scaleLt, scaleLte, scaleGt, scaleGte, scaleAnyRowLt/Lte/Gt/Gte, answered, empty
  choiceIndexes er 0-baserede indekser i choiceOptions.

Sektioner: title, stableKey, order, showWhen, questions[].

Evaluering: "${evaluation.title}" / klasse "${evaluation.classLabel}".`;

    const structureJson = JSON.stringify(
      { sections: currentStructure },
      null,
      2,
    );

    const history = dto.messages.slice(-30).map((m) => ({
      role: m.role as 'user' | 'assistant',
      content: m.content.slice(0, 8000),
    }));

    const raw = await this.aiService.chat(
      [
        { role: 'system', content: system },
        {
          role: 'user',
          content: `Nuværende struktur (JSON):\n${structureJson}\n\nSvar på den seneste besked i historikken nedenfor. Historik følger i de næste beskeder.`,
        },
        ...history,
      ],
      { json: true },
    );

    let parsed: { reply?: unknown; proposal?: unknown };
    try {
      parsed = JSON.parse(raw) as { reply?: unknown; proposal?: unknown };
    } catch {
      throw new ServiceUnavailableException(
        'AI returnerede ugyldigt JSON-svar',
      );
    }

    const reply =
      typeof parsed.reply === 'string' && parsed.reply.trim()
        ? parsed.reply.trim()
        : 'Jeg har et forslag — se knappen Anvend hvis der er en struktur.';

    const proposal = this.sanitizeBuilderProposal(parsed.proposal);

    return {
      reply,
      proposal,
      generatedAt: new Date().toISOString(),
    };
  }

  private sanitizeBuilderProposal(
    raw: unknown,
  ): { sections: BuilderProposalSection[] } | null {
    if (!raw || typeof raw !== 'object') return null;
    const root = raw as { sections?: unknown };
    if (!Array.isArray(root.sections) || root.sections.length === 0) {
      return null;
    }

    const sections: BuilderProposalSection[] = [];
    for (let sIndex = 0; sIndex < root.sections.length; sIndex++) {
      const s = root.sections[sIndex];
      if (!s || typeof s !== 'object') continue;
      const section = s as Record<string, unknown>;
      const title =
        typeof section.title === 'string' && section.title.trim()
          ? section.title.trim()
          : `Sektion ${sIndex + 1}`;
      const questionsRaw = Array.isArray(section.questions)
        ? section.questions
        : [];
      const questions: QuestionInputDto[] = [];
      for (let qIndex = 0; qIndex < questionsRaw.length; qIndex++) {
        const q = questionsRaw[qIndex];
        if (!q || typeof q !== 'object') continue;
        const row = q as Record<string, unknown>;
        const typeRaw = String(row.type || '').toUpperCase();
        if (!QUESTION_TYPES.has(typeRaw)) continue;
        const type = typeRaw as QuestionType;
        const text =
          typeof row.text === 'string' && row.text.trim()
            ? row.text.trim()
            : `Spørgsmål ${qIndex + 1}`;
        const stableKey =
          typeof row.stableKey === 'string' && row.stableKey.trim()
            ? row.stableKey.trim()
            : `q-${sIndex}-${qIndex}`;
        const question: QuestionInputDto = {
          type,
          text,
          order: typeof row.order === 'number' ? row.order : qIndex,
          required: row.required !== false,
          stableKey,
          showWhen:
            (normalizeShowWhen(row.showWhen) as Record<
              string,
              unknown
            > | null) ?? null,
        };
        if (type === QuestionType.SCALE) {
          const min =
            typeof row.scaleMin === 'number' ? row.scaleMin : 1;
          const max =
            typeof row.scaleMax === 'number' ? row.scaleMax : 4;
          if (!validScaleRange(min, max)) return null;
          question.scaleMin = min;
          question.scaleMax = max;
          question.scaleLabels = Array.isArray(row.scaleLabels)
            ? row.scaleLabels.map((l) => String(l))
            : [];
          const items = Array.isArray(row.matrixItems)
            ? row.matrixItems.map((i) => String(i).trim()).filter(Boolean)
            : [];
          question.matrixItems = items.length > 0 ? items : [text];
        } else if (
          type === QuestionType.SINGLE_CHOICE ||
          type === QuestionType.MULTI_CHOICE
        ) {
          const opts = Array.isArray(row.choiceOptions)
            ? row.choiceOptions.map((o) => String(o).trim()).filter(Boolean)
            : [];
          question.choiceOptions =
            opts.length >= 2 ? opts : ['Mulighed 1', 'Mulighed 2'];
        } else if (type === QuestionType.YES_NO) {
          question.choiceOptions = ['Ja', 'Nej'];
        }
        questions.push(question);
      }
      if (questions.length === 0) continue;
      sections.push({
        title,
        order: typeof section.order === 'number' ? section.order : sIndex,
        stableKey:
          typeof section.stableKey === 'string' && section.stableKey.trim()
            ? section.stableKey.trim()
            : `section-${sIndex}`,
        showWhen:
          (normalizeShowWhen(section.showWhen) as Record<
            string,
            unknown
          > | null) ?? null,
        questions,
      });
    }

    if (sections.length === 0) return null;
    return { sections };
  }

  private async resolveCustomCode(raw: string): Promise<string> {
    const code = raw.trim().toUpperCase();
    if (!/^[A-HJ-NP-Z2-9]{4,12}$/.test(code)) {
      throw new BadRequestException(
        'Kode må kun indeholde bogstaver og tal (uden I, O, 0, 1) – 4 til 12 tegn',
      );
    }
    const existing = await this.prisma.evaluation.findUnique({
      where: { code },
    });
    if (existing) {
      throw new BadRequestException('Koden er allerede i brug');
    }
    return code;
  }

  private async generateUniqueCode(): Promise<string> {
    for (let attempt = 0; attempt < 20; attempt++) {
      let code = '';
      for (let i = 0; i < 6; i++) {
        code += CODE_ALPHABET[randomInt(CODE_ALPHABET.length)];
      }
      const existing = await this.prisma.evaluation.findUnique({
        where: { code },
      });
      if (!existing) {
        return code;
      }
    }
    throw new BadRequestException('Kunne ikke generere unik kode');
  }
}
