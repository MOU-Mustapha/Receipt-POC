/** Plain-words reasons shown under the two fields when no number was found. */
export function reasonText(reason: string | null): string {
  switch (reason) {
    case 'QrWithoutNumber': return 'قُرئ رمز QR لكنه لا يحتوي على الرقم المطلوب.'
    case 'NoQrAndNoTextMatch': return 'لم يُعثر على رمز QR في الملف.'
    case 'QrUnreadable': return 'يوجد رمز QR في الإيصال لكن تعذرت قراءته.'
    case 'TextMatchFailedValidation': return 'وُجد رقم مطبوع لكنه لا يطابق الصيغة المطلوبة، فلم يُؤخذ.'
    case 'SeveralCandidates': return 'وُجدت عدة أرقام محتملة ولا يمكن تحديد الصحيح منها، فلم يُؤخذ أي رقم.'
    case 'TimedOut': return 'استغرقت القراءة وقتاً أطول من المسموح.'
    case 'ReadError': return 'تعذرت قراءة الملف.'
    default: return 'لم يُعثر على الرقم.'
  }
}

export const STATUS_AR: Record<number, string> = {
  0: 'لم تتم المحاولة',
  1: 'مقروء من رمز QR',
  // 2-3 were numbers read from printed text (OCR), which this POC no longer does (reference only)
  2: 'مقروء من النص المطبوع (QR بدون رقم)',
  3: 'مقروء من النص المطبوع (بدون QR)',
  4: 'غير موجود (QR بدون رقم)',
  5: 'غير موجود (لا QR ولا نص)',
  6: 'رقم لا يطابق الصيغة',
  7: 'تعارض أو عدة أرقام',
  8: 'فشلت القراءة',
  // 9-11 belong to the external integration, which is not part of this POC (kept for reference only)
  9: 'من الجهة الخارجية',
  10: 'الجهة الخارجية لم تجد الرقم',
  11: 'فشل الاستعلام الخارجي',
  12: 'أُعيد تعيين الرقم (مسؤول)',
}

/** The QR text as read. If it is JSON only its values are shown, one per line, without the keys (display only, nothing is extracted). */
export function prettyQr(text: string | null): string {
  if (!text) return ''
  try {
    const out: string[] = []
    const walk = (v: unknown) => {
      if (v !== null && typeof v === 'object') Object.values(v as object).forEach(walk)
      else out.push(String(v))
    }
    walk(JSON.parse(text))
    return out.join('\n')
  } catch { return text }
}
