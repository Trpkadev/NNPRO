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

export function useMyFilesQuery(
  params?: MaybeRefOrGetter<QueryParameters | undefined>,
  enabled: MaybeRefOrGetter<boolean> = true,
) {
  return useQuery({
    queryKey: computed(() => queryKeys.users.myFiles(toValue(params))),
    queryFn: () => usersService.getMyFiles(toValue(params)),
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
    onSuccess: () => {
      // Backend zneplatní všechny relace a smaže refresh cookie
      authStore.clearAuth()
      queryClient.clear()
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
