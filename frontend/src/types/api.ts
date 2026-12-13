// ============================================================================
// Společné obálky a metadata (Wrapper & Metadata)
// ============================================================================

export interface PaginationMetadata {
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
  hasNextPage: boolean
  hasPreviousPage: boolean
}

export interface SortingMetadata {
  sortBy: string | null
  isDescending: boolean
}

export interface FilterMetadata {
  appliedFilters?: Record<string, string>
}

export interface ServerMetadata {
  timestamp: string
  executionTimeMs?: number
}

export interface Metadata {
  pagination?: PaginationMetadata | null
  sorting?: SortingMetadata | null
  filters?: FilterMetadata | null
  serverInfo?: ServerMetadata | null
}

export interface ApiWrapper<T> {
  data: T
  metadata?: Metadata | null
}

export interface ProblemDetails {
  type?: string | null
  title?: string | null
  status?: number | null
  detail?: string | null
  instance?: string | null
  errors?: Record<string, string[]>
  [key: string]: unknown
}

// ============================================================================
// Dotazovací parametry (Query Parameters)
// ============================================================================

export interface QueryParameters {
  Page?: number
  PageSize?: number
  SortBy?: string
  Descending?: boolean
  Filters?: string | Record<string, unknown>
}

export interface CourseThumbnailQueryParameters extends QueryParameters {
  MaxDescriptionLength?: number
}

// ============================================================================
// Autentizace (Authentication)
// ============================================================================

export interface LoginRequestDto {
  username?: string | null
  email?: string | null
  password: string
  deviceName?: string | null
}

export interface RegisterRequestDto {
  username: string
  email: string
  password: string
  deviceName?: string | null
}

export interface AuthUserDto {
  id: number
  username: string
  email: string
  role: UserRole | string
}

export interface AuthResponseDto {
  accessToken: string
  expiresAtUtc: string
  tokenType?: string
  user: AuthUserDto
}

// ============================================================================
// Uživatelé, role a administrace (Users, RBAC & Administration)
// ============================================================================

export const UserRoles = {
  Admin: 'Admin',
  Instructor: 'Instructor',
  Student: 'Student',
} as const

export type UserRole = (typeof UserRoles)[keyof typeof UserRoles]

export interface UserResponseDto {
  id: number
  username: string
  email: string
  role: UserRole | string
  enrollmentCount: number
  activeSessionCount: number
}

export interface UpdateUserRequestDto {
  username: string
  email: string
  currentPassword: string
  password?: string | null
}

export interface AdminUpdateUserRequestDto {
  username: string
  email: string
  password?: string | null
}

export interface UpdateUserRoleRequestDto {
  role: UserRole
}

export interface AdminUserCourseSummaryDto {
  id: number
  title: string
  completedLessons: number
  totalLessons: number
  progressPercent: number
}

export interface AdminSessionResponseDto {
  sessionId: string
  deviceName: string | null
  userAgent: string | null
  createdByIp: string | null
  createdAtUtc: string
  expiresAtUtc: string
}

export interface AdminUserDetailsDto {
  id: number
  username: string
  email: string
  role: UserRole | string
  enrollmentCount: number
  lessonProgressCount: number
  quizAttemptCount: number
  activeSessionCount: number
  sessions: AdminSessionResponseDto[]
  enrolledCourses: AdminUserCourseSummaryDto[]
}

export interface UserCourseResponseDto {
  id: number
  title: string
  shortDescription: string
  instructors: CourseInstructorResponseDto[]
  completedLessons: number
  totalLessons: number
  progressPercent: number
  nextLessonId: number | null
  nextLessonTitle: string | null
}

export interface UserLessonProgressResponseDto {
  lessonId: number
  lessonTitle: string
  sectionId: number
  courseId: number
  isCompleted: boolean
  completedAtUtc: string | null
}

// ============================================================================
// Kurzy (Courses)
// ============================================================================

export interface CourseCreateRequestDto {
  title: string
  description: string
  accessKey: string | null
}

export interface CourseUpdateRequestDto {
  title: string
  description: string
  accessKey: string | null
}

export interface CourseUpdateInstructorsRequestDto {
  instructorIds: number[]
}

export interface CourseInstructorResponseDto {
  id: number
  username: string
  email?: string
}

export interface CourseResponseDto {
  id: number
  title: string
  description: string
  hasAccess: boolean
  instructors: CourseInstructorResponseDto[]
  enrolledStudentsCount: number
  sectionsCount: number
  lessonsCount: number
}

export interface CourseDetailResponseDto {
  id: number
  title: string
  description: string
  hasAccess: boolean
  instructors: CourseInstructorResponseDto[]
  sections: SectionDetailResponseDto[]
  completedLessons: number
  totalLessons: number
  progressPercent: number
}

export interface CourseThumbnailResponseDto {
  id: number
  title: string
  shortDescription: string
  needsAccessKey: boolean
  hasAccess: boolean
  isEnrolled: boolean
  instructors: CourseInstructorResponseDto[]
  totalLessons: number
  completedLessons: number
  progressPercent: number
}

// ============================================================================
// Zápisy do kurzů (Enrollments)
// ============================================================================

export interface EnrollmentRequestDto {
  courseId: number
  accessKey: string | null
}

export interface ForceEnrollmentRequestDto {
  studentId: number
  courseId: number
}

export interface EnrolledStudentResponseDto {
  id: number
  username: string
  email: string
  enrolledAtUtc: string
  completedLessons: number
  totalLessons: number
  progressPercent: number
}

// ============================================================================
// Sekce (Sections)
// ============================================================================

export interface UpdateSectionRequestDto {
  title: string
  order: number
}

export interface CreateSectionRequestDto extends UpdateSectionRequestDto {
  courseId: number
}

export interface SectionResponseDto {
  id: number
  title: string
  order: number
  courseId: number
  totalLessons: number
  completedLessons: number
}

export interface SectionDetailResponseDto {
  id: number
  title: string
  order: number
  courseId: number
  totalLessons: number
  completedLessons: number
  lessons: LessonSummaryResponseDto[]
  quizzes: QuizSummaryResponseDto[]
}

// ============================================================================
// Lekce a přílohy (Lessons & Attachments)
// ============================================================================

export interface CreateLessonRequestDto {
  title: string
  content: string
  videoId: number | null
  order: number
  sectionId: number
}

export type UpdateLessonRequestDto = CreateLessonRequestDto

export interface LessonSummaryResponseDto {
  id: number
  title: string
  order: number
  sectionId: number
  hasVideo: boolean
  attachmentsCount: number
  isCompleted: boolean
  completedAtUtc: string | null
}

export interface LessonNeighborDto {
  id: number
  title: string
  sectionId: number
}

export interface LessonResponseDto {
  id: number
  title: string
  content: string
  videoId: number | null
  order: number
  sectionId: number
  sectionTitle: string
  courseId: number
  courseTitle: string
  isCompleted: boolean
  completedAtUtc: string | null
  attachments: AttachmentResponseDto[]
  previousLesson: LessonNeighborDto | null
  nextLesson: LessonNeighborDto | null
}

export interface UpdateProgressDto {
  isCompleted: boolean
}

export interface AttachmentRequestDto {
  lessonId: number
  fileId: number
}

export interface AttachmentResponseDto {
  id: number
  fileName: string
  contentType: string
  sizeBytes: number
  lessonId: number
}

export interface FileResponseDto {
  id: number
  fileName: string
  contentType: string
  sizeBytes: number
  createdAtUtc: string
  ownerId: number
}

// ============================================================================
// Kvízy a pokusy (Quizzes & Quiz Attempts)
// ============================================================================

export interface CreateQuizRequestDto {
  title: string
  sectionId: number
  maxAttempts: number | null
  timeLimitSeconds: number | null
  passingThresholdPercent: number
  randomizeQuestions: boolean
  randomizeAnswers: boolean
}

export type UpdateQuizRequestDto = CreateQuizRequestDto

export interface QuizSummaryResponseDto {
  id: number
  title: string
  maxAttempts: number | null
  timeLimitSeconds: number | null
  passingThresholdPercent: number
  sectionId: number
  questionsCount: number
  myAttemptsCount: number
  bestScorePercent: number | null
  isPassed: boolean
}

export interface MyQuizAttemptResponseDto {
  id: number
  startedAtUtc: string
  submittedAtUtc: string | null
  scorePercent: number
  isPassed: boolean
}

export interface QuizResponseDto {
  id: number
  title: string
  maxAttempts: number | null
  timeLimitSeconds: number | null
  passingThresholdPercent: number
  randomizeQuestions: boolean
  randomizeAnswers: boolean
  sectionId: number
  sectionTitle: string
  courseId: number
  questions: QuestionWithOptionsResponseDto[]
  myAttempts: MyQuizAttemptResponseDto[]
}

export interface QuizEditorResponseDto {
  id: number
  title: string
  maxAttempts: number | null
  timeLimitSeconds: number | null
  passingThresholdPercent: number
  randomizeQuestions: boolean
  randomizeAnswers: boolean
  sectionId: number
  questions: QuestionEditorResponseDto[]
}

export interface StartAttemptRequestDto {
  quizId: number
}

export interface EndAttemptRequestDto {
  attemptId: number
  answersJson: string
}

export interface QuizAttemptResponseDto {
  id: number
  quizId: number
  attempterId: number
  attempterUsername: string
  attempterEmail: string
  startedAtUtc: string
  submittedAtUtc: string | null
  scorePercent: number
  isPassed: boolean
}

export interface QuizAttemptOptionResponseDto {
  id: number
  text: string
  imageId: number | null
  isCorrect: boolean | null
  questionId: number
}

export interface QuizAttemptQuestionResultDto {
  id: number
  text: string
  imageId: number | null
  type: QuestionType
  points: number
  awardedPoints: number
  isFullyCorrect: boolean
  selectedOptionIds: number[] | null
  options: QuizAttemptOptionResponseDto[]
}

export interface QuizAttemptDetailResponseDto {
  id: number
  quizId: number
  quizTitle: string
  passingThresholdPercent: number
  attempterId: number
  startedAtUtc: string
  submittedAtUtc: string | null
  scorePercent: number
  isPassed: boolean
  answerIdsByQuestionId: Record<string, number[] | null>
  questions: QuizAttemptQuestionResultDto[]
}

// ============================================================================
// Otázky a možnosti odpovědí (Questions & Answer Options)
// ============================================================================

export const QuestionTypes = {
  SingleChoice: 'SingleChoice',
  MultipleChoice: 'MultipleChoice',
  TrueFalse: 'TrueFalse',
} as const

export type QuestionType = (typeof QuestionTypes)[keyof typeof QuestionTypes]

export interface CreateQuestionRequestDto {
  text: string
  imageId: number | null
  type: QuestionType | string
  points: number
  quizId: number
}

export type UpdateQuestionRequestDto = CreateQuestionRequestDto

export interface QuestionResponseDto {
  id: number
  text: string
  imageId: number | null
  type: QuestionType
  points: number
  quizId: number
}

export interface QuestionWithOptionsResponseDto extends QuestionResponseDto {
  options: AnswerOptionResponseDto[]
}

export interface QuestionEditorResponseDto extends QuestionResponseDto {
  options: AnswerOptionEditorResponseDto[]
}

export interface CreateAnswerOptionRequestDto {
  text: string
  imageId: number | null
  isCorrect: boolean
}

export interface UpdateAnswerOptionRequestDto {
  text: string
  imageId: number | null
  isCorrect: boolean
}

export interface AnswerOptionResponseDto {
  id: number
  text: string
  imageId: number | null
  questionId: number
}

export interface AnswerOptionEditorResponseDto {
  id: number
  text: string
  imageId: number | null
  isCorrect: boolean
  questionId: number
}

// ============================================================================
// Typové aliasy pro OpenAPI Wrapper schémata
// ============================================================================

export type WrapperOfUint = ApiWrapper<number>
export type WrapperOfAdminSessionResponseDtoList = ApiWrapper<AdminSessionResponseDto[]>
export type WrapperOfAdminUserDetailsDto = ApiWrapper<AdminUserDetailsDto>
export type WrapperOfAnswerOptionEditorResponseDtoList = ApiWrapper<AnswerOptionEditorResponseDto[]>
export type WrapperOfAnswerOptionResponseDtoList = ApiWrapper<AnswerOptionResponseDto[]>
export type WrapperOfAttachmentResponseDtoList = ApiWrapper<AttachmentResponseDto[]>
export type WrapperOfAuthResponseDto = ApiWrapper<AuthResponseDto>
export type WrapperOfCourseInstructorResponseDtoList = ApiWrapper<CourseInstructorResponseDto[]>
export type WrapperOfCourseDetailResponseDto = ApiWrapper<CourseDetailResponseDto>
export type WrapperOfCourseResponseDto = ApiWrapper<CourseResponseDto>
export type WrapperOfCourseResponseDtoList = ApiWrapper<CourseResponseDto[]>
export type WrapperOfCourseThumbnailResponseDtoList = ApiWrapper<CourseThumbnailResponseDto[]>
export type WrapperOfFileResponseDto = ApiWrapper<FileResponseDto>
export type WrapperOfLessonResponseDto = ApiWrapper<LessonResponseDto>
export type WrapperOfLessonResponseDtoList = ApiWrapper<LessonResponseDto[]>
export type WrapperOfLessonSummaryResponseDtoList = ApiWrapper<LessonSummaryResponseDto[]>
export type WrapperOfMyQuizAttemptResponseDtoList = ApiWrapper<MyQuizAttemptResponseDto[]>
export type WrapperOfQuestionResponseDto = ApiWrapper<QuestionResponseDto>
export type WrapperOfQuestionResponseDtoList = ApiWrapper<QuestionResponseDto[]>
export type WrapperOfQuestionWithOptionsResponseDtoList = ApiWrapper<
  QuestionWithOptionsResponseDto[]
>
export type WrapperOfQuizAttemptResponseDto = ApiWrapper<QuizAttemptResponseDto>
export type WrapperOfQuizAttemptDetailResponseDto = ApiWrapper<QuizAttemptDetailResponseDto>
export type WrapperOfQuizAttemptResponseDtoList = ApiWrapper<QuizAttemptResponseDto[]>
export type WrapperOfQuizEditorResponseDto = ApiWrapper<QuizEditorResponseDto>
export type WrapperOfQuizResponseDto = ApiWrapper<QuizResponseDto>
export type WrapperOfQuizResponseDtoList = ApiWrapper<QuizResponseDto[]>
export type WrapperOfQuizSummaryResponseDtoList = ApiWrapper<QuizSummaryResponseDto[]>
export type WrapperOfSectionDetailResponseDtoList = ApiWrapper<SectionDetailResponseDto[]>
export type WrapperOfSectionResponseDto = ApiWrapper<SectionResponseDto>
export type WrapperOfSectionResponseDtoList = ApiWrapper<SectionResponseDto[]>
export type WrapperOfUserCourseResponseDtoList = ApiWrapper<UserCourseResponseDto[]>
export type WrapperOfUserLessonProgressResponseDtoList = ApiWrapper<UserLessonProgressResponseDto[]>
export type WrapperOfUserResponseDto = ApiWrapper<UserResponseDto>
export type WrapperOfUserResponseDtoList = ApiWrapper<UserResponseDto[]>
export type WrapperOfEnrolledStudentResponseDtoList = ApiWrapper<EnrolledStudentResponseDto[]>
