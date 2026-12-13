export const usersService = {
  /**
   * Vyhledání uživatele podle jména nebo e-mailu (GET /api/users)
   */
  async searchUsers(
    field: 'Username' | 'Email',
    value: string,
  ): Promise<WrapperOfUserResponseDtoList> {
    const { data } = await api.get<WrapperOfUserResponseDtoList>('/api/users', {
      params: serializeQueryParams({
        Page: 1,
        PageSize: 100,
        Filters: { [field]: value },
      }),
    })
    return data
  },

  /**
   * Seznam zapsaných kurzů aktuálně přihlášeného uživatele (GET /api/users/me/courses)
   */
  async getMyCourses(params?: QueryParameters): Promise<WrapperOfUserCourseResponseDtoList> {
    const { data } = await api.get<WrapperOfUserCourseResponseDtoList>('/api/users/me/courses', {
      params: serializeQueryParams(params),
    })
    return data
  },

  /**
   * Seznam nahraných souborů aktuálně přihlášeného uživatele (GET /api/users/me/files)
   */
  async getMyFiles(params?: QueryParameters): Promise<WrapperOfFileResponseDtoList> {
    const { data } = await api.get<WrapperOfFileResponseDtoList>('/api/users/me/files', {
      params: serializeQueryParams(params),
    })
    return data
  },

  /**
   * Studijní postup aktuálně přihlášeného uživatele v kurzu
   * (GET /api/users/me/progress/{courseId})
   */
  async getMyProgress(
    courseId: number,
    params?: QueryParameters,
  ): Promise<WrapperOfUserLessonProgressResponseDtoList> {
    const { data } = await api.get<WrapperOfUserLessonProgressResponseDtoList>(
      `/api/users/me/progress/${courseId}`,
      {
        params: serializeQueryParams(params),
      },
    )
    return data
  },

  /**
   * Úprava aktuálně přihlášeného uživatele (PUT /api/users)
   */
  async updateCurrent(payload: UpdateUserRequestDto): Promise<void> {
    await api.put('/api/users', payload)
  },

  /**
   * Smazání aktuálně přihlášeného uživatele (DELETE /api/users)
   */
  async removeCurrent(): Promise<void> {
    await api.delete('/api/users')
  },
}
