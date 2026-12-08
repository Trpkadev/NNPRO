export const filesService = {
  /**
   * Nahrání souboru (POST /api/files, multipart/form-data)
   */
  async upload(file: File): Promise<number> {
    const formData = new FormData()
    formData.append('file', file)

    const { data } = await api.post<WrapperOfUint>('/api/files', formData, {
      headers: {
        'Content-Type': 'multipart/form-data',
      },
    })

    return Number(data.data)
  },

  /**
   * Metadata souboru (GET /api/files/{fileId})
   */
  async getById(fileId: number): Promise<FileResponseDto> {
    const { data } = await api.get<WrapperOfFileResponseDto>(`/api/files/${fileId}`)
    return data.data
  },

  /**
   * Stažení souboru jako Blob (GET /api/files/{fileId}/download)
   */
  async download(fileId: number): Promise<{ blob: Blob; fileName: string | null }> {
    const response = await api.get<Blob>(`/api/files/${fileId}/download`, {
      responseType: 'blob',
    })

    const disposition = response.headers['content-disposition']
    let fileName: string | null = null

    if (typeof disposition === 'string') {
      const utfMatch = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
      const plainMatch = /filename="?([^";]+)"?/i.exec(disposition)
      const rawName = utfMatch?.[1] ?? plainMatch?.[1]
      if (rawName) {
        try {
          fileName = decodeURIComponent(rawName)
        } catch {
          fileName = rawName
        }
      }
    }

    return {
      blob: response.data,
      fileName,
    }
  },

  /**
   * Smazání souboru (DELETE /api/files/{fileId})
   */
  async remove(fileId: number): Promise<void> {
    await api.delete(`/api/files/${fileId}`)
  },
}

/**
 * Stáhne soubor přes autentizovaný request a spustí prohlížečové uložení.
 */
export async function downloadAndSaveFile(
  fileId: number,
  fallbackFileName = 'download',
): Promise<void> {
  const { blob, fileName } = await filesService.download(fileId)
  const objectUrl = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = objectUrl
  link.download = fileName || fallbackFileName
  link.click()
  URL.revokeObjectURL(objectUrl)
}
