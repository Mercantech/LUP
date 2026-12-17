import { ForbiddenException, Injectable, UnauthorizedException } from '@nestjs/common';
import { isUUID } from 'class-validator';
import { randomUUID } from 'node:crypto';
import { Prisma } from '@prisma/client';
import { PrismaService } from '../prisma/prisma.service';
import { MercantecJwtPayload } from './mercantec-jwt';

// Same teacher roles and claim names as LUP's api/Auth/UserClaims.cs.
const teacherRoles = new Set(['admin', 'underviser', 'teacher', 'instructor']);

@Injectable()
export class AuthService {
  constructor(private readonly prisma: PrismaService) {}

  async ensureFromClaims(payload: MercantecJwtPayload) {
    if (typeof payload.sub !== 'string' || !isUUID(payload.sub) ||
        payload.sub === '00000000-0000-0000-0000-000000000000' || !Number.isFinite(payload.exp)) {
      throw new UnauthorizedException('Ugyldig identitet eller udløbsdato');
    }
    const roles = Object.entries(payload).flatMap(([key, value]) =>
      key === 'role' || key === 'roles' || key.toLowerCase().endsWith('/role')
        ? [value].flat()
        : [],
    );
    if (!roles.some(role => typeof role === 'string' && teacherRoles.has(role.toLowerCase()))) {
      throw new ForbiddenException('Kun undervisere har adgang');
    }

    // Only the signed sub binds a teacher. Legacy rows with no externalId
    // are never attached by matching a name or an email address.
    const where = { externalId: payload.sub };
    const select = { id: true };
    const known = await this.prisma.teacher.findUnique({ where, select });
    if (known) return known;
    try {
      return await this.prisma.teacher.create({
        data: {
          externalId: payload.sub,
          // Required unique legacy column. Login and contact details stay in LUP.
          email: `${randomUUID()}@eval.invalid`,
          name: 'Underviser',
        },
        select,
      });
    } catch (error) {
      // A dashboard can fetch templates and evaluations simultaneously on first login.
      if (error instanceof Prisma.PrismaClientKnownRequestError && error.code === 'P2002') {
        return this.prisma.teacher.findUniqueOrThrow({ where, select });
      }
      throw error;
    }
  }
}
