export function useMyCoursesQuery(
  params?: MaybeRefOrGetter<QueryParameters | undefined>,
  enabled: MaybeRefOrGetter<boolean> = true,
) {
  return useQuery({
    queryKey: computed(() => queryKeys.users.myCourses(toValue(params))),
    queryFn: () => usersService.getMyCourses(toValue(params)),
    enabled: computed(() => toValue(enabled)),
  })
}

export function useMyProgressQuery(
  courseId: MaybeRefOrGetter<number>,
  params?: MaybeRefOrGetter<QueryParameters | undefined>,
  enabled: MaybeRefOrGetter<boolean> = true,
) {
  return useQuery({
    queryKey: computed(() =>
      queryKeys.users.myProgress(toValue(courseId), toValue(params)),
    ),
    queryFn: () => usersService.getMyProgress(toValue(courseId), toValue(params)),
    enabled: computed(() => toValue(enabled) && Number(toValue(courseId)) > 0),
  })
}

export function useUpdateCurrentUserMutation() {
  const authStore = useAuthStore()
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (payload: UpdateUserRequestDto) => usersService.updateCurrent(payload),
    onSuccess: async () => {
      await authStore.refreshTokens()
      queryClient.invalidateQueries({ queryKey: queryKeys.users.all })
      queryClient.invalidateQueries({ queryKey: queryKeys.admin.users() })
    },
  })
}

export function useDeleteCurrentUserMutation() {
  const authStore = useAuthStore()
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: () => usersService.removeCurrent(),
    onSuccess: () => {
      authStore.clearAuth()
      queryClient.clear()
    },
  })
}

export function useUpdateUserMutation() {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ userId, payload }: { userId: number; payload: UpdateUserRequestDto }) =>
      usersService.update(userId, payload),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.admin.userDetail(variables.userId) })
      queryClient.invalidateQueries({ queryKey: queryKeys.admin.users() })
    },
  })
}

export function useDeleteUserMutation() {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (userId: number) => usersService.remove(userId),
    onSuccess: (_data, userId) => {
      queryClient.removeQueries({ queryKey: queryKeys.admin.userDetail(userId) })
      queryClient.invalidateQueries({ queryKey: queryKeys.admin.users() })
    },
  })
}
